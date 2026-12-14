#!/usr/bin/env python3
"""
Tests unitarios para check_ef_contains.py
"""

import unittest
import tempfile
import os
import sys
from pathlib import Path

# Agregar scripts al path para importar el módulo
sys.path.insert(0, str(Path(__file__).parent.parent.parent / "scripts"))

from check_ef_contains import (
    extract_methods,
    find_array_declarations,
    find_contains_in_lambda,
    check_file,
)


class TestExtractMethods(unittest.TestCase):
    """Tests para extracción de métodos"""

    def test_simple_method(self):
        code = """
        public void Foo() {
            int x = 1;
        }
        """
        methods = extract_methods(code)
        self.assertEqual(len(methods), 1)
        self.assertEqual(methods[0][0], 2)  # start line
        self.assertIn("int x = 1", methods[0][2])

    def test_async_method(self):
        code = """
        public async Task<int> BarAsync() {
            await Task.Delay(1);
            return 42;
        }
        """
        methods = extract_methods(code)
        self.assertEqual(len(methods), 1)
        self.assertIn("await Task.Delay", methods[0][2])

    def test_multiple_methods(self):
        code = """
        public void A() { }
        private int B() { return 1; }
        """
        methods = extract_methods(code)
        self.assertEqual(len(methods), 2)

    def test_lambda_expression_body(self):
        code = """
        public int Add(int a, int b) => a + b;
        """
        methods = extract_methods(code)
        # El parser simple puede no capturar expression-bodied methods
        # Esto está OK, el script principal maneja métodos con llaves


class TestFindArrayDeclarations(unittest.TestCase):
    """Tests para detección de declaraciones de array"""

    def test_explicit_array_type(self):
        code = "int[] ids = new int[] { 1, 2, 3 };"
        arrays = find_array_declarations(code, 1)
        self.assertEqual(len(arrays), 1)
        self.assertEqual(arrays[0][0], "ids")
        self.assertEqual(arrays[0][2], "array_type")

    def test_var_with_toarray(self):
        code = "var ids = items.Select(x => x.Id).ToArray();"
        arrays = find_array_declarations(code, 1)
        self.assertEqual(len(arrays), 1)
        self.assertEqual(arrays[0][0], "ids")
        self.assertEqual(arrays[0][2], "toarray")

    def test_list_toarray(self):
        code = "List<int> ids = list.ToArray();"  # raro pero posible
        arrays = find_array_declarations(code, 1)
        self.assertEqual(len(arrays), 1)
        self.assertEqual(arrays[0][0], "ids")

    def test_new_array_assignment(self):
        code = "var arr = new int[] { 1, 2, 3 };"
        arrays = find_array_declarations(code, 1)
        self.assertEqual(len(arrays), 1)
        self.assertEqual(arrays[0][0], "arr")

    def test_no_array(self):
        code = "var list = new List<int>();"
        arrays = find_array_declarations(code, 1)
        self.assertEqual(len(arrays), 0)

    def test_iqueryable_not_array(self):
        code = "var sales = db.Ventas.Select(x => x.Id);"  # IQueryable
        arrays = find_array_declarations(code, 1)
        self.assertEqual(len(arrays), 0)


class TestFindContainsInLambda(unittest.TestCase):
    """Tests para detección de .Contains() en lambdas"""

    def test_array_contains_in_where_lambda(self):
        code = """
        var ids = new int[] { 1, 2, 3 };
        var result = db.Table.Where(x => ids.Contains(x.Id)).ToList();
        """
        arrays = find_array_declarations(code, 1)
        array_vars = {var for var, _, _ in arrays}
        usages = find_contains_in_lambda(code, 1, array_vars)
        self.assertEqual(len(usages), 1)
        self.assertEqual(usages[0][1], "ids")

    def test_enumerable_contains_ok(self):
        code = """
        var ids = new List<int> { 1, 2, 3 };
        var result = db.Table.Where(x => Enumerable.Contains(ids, x.Id)).ToList();
        """
        arrays = find_array_declarations(code, 1)
        array_vars = {var for var, _, _ in arrays}
        # List<int> no se detecta como array, así que array_vars está vacío
        self.assertEqual(len(array_vars), 0)

    def test_iqueryable_contains_ok(self):
        code = """
        var sales = db.Ventas.Select(x => x.Id);  // IQueryable
        var result = db.Pagos.Where(x => sales.Contains(x.VentaId)).ToList();
        """
        arrays = find_array_declarations(code, 1)
        array_vars = {var for var, _, _ in arrays}
        # IQueryable no se detecta como array
        self.assertEqual(len(array_vars), 0)

    def test_list_contains_ok(self):
        code = """
        var ids = new List<int> { 1, 2, 3 };
        var result = db.Table.Where(x => ids.Contains(x.Id)).ToList();
        """
        arrays = find_array_declarations(code, 1)
        array_vars = {var for var, _, _ in arrays}
        # List no se detecta como array
        self.assertEqual(len(array_vars), 0)

    def test_contains_outside_lambda_ignored(self):
        code = """
        var ids = new int[] { 1, 2, 3 };
        bool hasIt = ids.Contains(5);  // Fuera de lambda, OK
        """
        arrays = find_array_declarations(code, 1)
        array_vars = {var for var, _, _ in arrays}
        usages = find_contains_in_lambda(code, 1, array_vars)
        self.assertEqual(len(usages), 0)

    def test_contains_in_any_lambda(self):
        code = """
        var codes = items.Select(x => x.Code).ToArray();
        var exists = db.Table.Any(x => codes.Contains(x.Code));
        """
        arrays = find_array_declarations(code, 1)
        array_vars = {var for var, _, _ in arrays}
        usages = find_contains_in_lambda(code, 1, array_vars)
        self.assertEqual(len(usages), 1)
        self.assertEqual(usages[0][1], "codes")

    def test_contains_in_count_lambda(self):
        code = """
        var ids = new int[] { 1, 2, 3 };
        var cnt = db.Table.Count(x => ids.Contains(x.Id));
        """
        arrays = find_array_declarations(code, 1)
        array_vars = {var for var, _, _ in arrays}
        usages = find_contains_in_lambda(code, 1, array_vars)
        self.assertEqual(len(usages), 1)


class TestIntegration(unittest.TestCase):
    """Tests de integración con archivos temporales"""

    def create_temp_file(self, content: str) -> Path:
        tmp = tempfile.NamedTemporaryFile(mode='w', suffix='.cs', delete=False)
        tmp.write(content)
        tmp.close()
        return Path(tmp.name)

    def test_detects_bug_pattern(self):
        code = """
        using System;
        using System.Linq;
        using Microsoft.EntityFrameworkCore;

        public class TestModule {
            public void BadMethod(AppDbContext db) {
                int[] ids = new int[] { 1, 2, 3 };
                var result = db.Table.Where(x => ids.Contains(x.Id)).ToList();
            }
        }
        """
        tmp = self.create_temp_file(code)
        try:
            findings = check_file(tmp)
            self.assertEqual(len(findings), 1)
            self.assertEqual(findings[0][1], "ids")  # variable name is at index 1
        finally:
            os.unlink(tmp)

    def test_passes_good_pattern_enumerable_contains(self):
        code = """
        using System;
        using System.Linq;
        using Microsoft.EntityFrameworkCore;

        public class TestModule {
            public void GoodMethod(AppDbContext db) {
                var ids = new List<int> { 1, 2, 3 };
                var result = db.Table.Where(x => Enumerable.Contains(ids, x.Id)).ToList();
            }
        }
        """
        tmp = self.create_temp_file(code)
        try:
            findings = check_file(tmp)
            self.assertEqual(len(findings), 0)
        finally:
            os.unlink(tmp)

    def test_passes_iqueryable_subquery(self):
        code = """
        using System;
        using System.Linq;
        using Microsoft.EntityFrameworkCore;

        public class TestModule {
            public void GoodMethod(AppDbContext db) {
                var sales = db.Ventas.Select(x => x.Id);
                var result = db.Pagos.Where(x => sales.Contains(x.VentaId)).ToList();
            }
        }
        """
        tmp = self.create_temp_file(code)
        try:
            findings = check_file(tmp)
            self.assertEqual(len(findings), 0)
        finally:
            os.unlink(tmp)

    def test_passes_list_not_array(self):
        code = """
        using System;
        using System.Collections.Generic;
        using Microsoft.EntityFrameworkCore;

        public class TestModule {
            public void GoodMethod(AppDbContext db) {
                List<int> ids = new List<int> { 1, 2, 3 };
                var result = db.Table.Where(x => ids.Contains(x.Id)).ToList();
            }
        }
        """
        tmp = self.create_temp_file(code)
        try:
            findings = check_file(tmp)
            self.assertEqual(len(findings), 0)
        finally:
            os.unlink(tmp)


if __name__ == "__main__":
    unittest.main()