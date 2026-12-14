#!/usr/bin/env python3
"""
Script para detectar el bug TypeLoadException de C# 14 + EF Core.

PROBLEMA:
- En lambdas de LINQ a EF (.Where, .Any, .Count, .FirstOrDefault...),
  usar `array.Contains(x.Prop)` con `array` de tipo `T[]` hace que el
  compilador elija `MemoryExtensions.Contains(ReadOnlySpan<T>)`.
- EF Core explota en runtime: "GenericArguments[1], 'System.ReadOnlySpan`1...'
  violates the constraint".

SOLUCIÓN:
- Usar `Enumerable.Contains(array, x.Prop)` (importando System.Linq).
- Una variable que sea `IQueryable` (subconsulta, ej. `sales` en ReportesModule)
  o `List<T>` NO tiene el bug.

ESTE SCRIPT:
- Recorre src/**/*.cs
- Detecta variables declaradas con `.ToArray()` o tipo `T[]` en el mismo método
- Avisa si después aparece `<var>.Contains(` dentro de una lambda
- Imprime archivo:línea + sugerencia `Enumerable.Contains(var, ...)`
- Exit 1 si hay hallazgos
"""

import os
import re
import sys
from pathlib import Path
from typing import List, Tuple, Set


def find_cs_files(root: Path) -> List[Path]:
    """Encuentra todos los archivos .cs bajo src/"""
    cs_files = []
    for path in root.rglob("*.cs"):
        # Ignorar archivos generados (migrations, obj, bin)
        parts = path.parts
        if "Migrations" in parts or "obj" in parts or "bin" in parts:
            continue
        cs_files.append(path)
    return cs_files


def extract_methods(content: str) -> List[Tuple[int, int, str]]:
    """
    Extrae métodos del código C#.
    Retorna lista de (start_line, end_line, method_content).
    Heurística simple: busca patrones de método y balancea llaves.
    """
    methods = []
    lines = content.split('\n')
    i = 0
    while i < len(lines):
        line = lines[i]
        # Detectar inicio de método (patrón simplificado)
        # Busca: modificadores + tipo + nombre + (params) { 
        match = re.search(
            r'(?:public|private|protected|internal|static|async|virtual|override|sealed|\s)*\s+'
            r'(?:Task<[^>]+>|IResult|IActionResult|ActionResult|void|bool|int|string|var|'
            r'IQueryable<[^>]+>|IEnumerable<[^>]+>|List<[^>]+>|'
            r'[A-Z][a-zA-Z0-9_]*<[^>]+>|[A-Z][a-zA-Z0-9_]*)\s+'
            r'([a-zA-Z_][a-zA-Z0-9_]*)\s*\([^)]*\)\s*(?:\{|=>)',
            line
        )
        if match:
            method_name = match.group(1)
            # Encontrar el cuerpo del método balanceando llaves
            start_line = i
            brace_count = 0
            found_open = False
            j = i
            while j < len(lines):
                for ch in lines[j]:
                    if ch == '{':
                        brace_count += 1
                        found_open = True
                    elif ch == '}':
                        brace_count -= 1
                if found_open and brace_count == 0:
                    end_line = j
                    method_content = '\n'.join(lines[start_line:end_line+1])
                    methods.append((start_line + 1, end_line + 1, method_content))
                    i = j
                    break
                j += 1
            else:
                # No se cerró, avanzar
                pass
        i += 1
    return methods


def find_array_declarations(method_content: str, method_start_line: int) -> List[Tuple[str, int, str]]:
    """
    Encuentra declaraciones de arrays (T[] o .ToArray()) en el método.
    Retorna lista de (variable_name, line_number, declaration_type).
    declaration_type: 'array_type' para T[] o 'toarray' para .ToArray()
    """
    results = []
    lines = method_content.split('\n')
    
    for idx, line in enumerate(lines):
        line_num = method_start_line + idx
        stripped = line.strip()
        
        # Patrón 1: tipo[] nombre = ... (ej: int[] ids = ...)
        # También captura: var ids = new int[] { ... }
        match = re.search(r'\b(\w+)\s*=\s*new\s+\w+\[\s*\]', stripped)
        if match:
            results.append((match.group(1), line_num, 'array_type'))
            continue
            
        # Patrón 2: T[] nombre (declaración explícita de array)
        match = re.search(r'\b\w+\[\s*\]\s+(\w+)\s*[=;]', stripped)
        if match:
            results.append((match.group(1), line_num, 'array_type'))
            continue
            
        # Patrón 3: .ToArray() asignado a variable
        # var ids = algo.ToArray()
        # List<int> ids = ... .ToArray()  (aunque esto sería raro)
        match = re.search(r'\b(var|\w+\[\s*\]|List<\w+>|IEnumerable<\w+>|IQueryable<\w+>)\s+(\w+)\s*=\s*.*\.ToArray\(\)', stripped)
        if match:
            results.append((match.group(2), line_num, 'toarray'))
            continue
            
        # Patrón 4: nombre = ... .ToArray() (sin tipo explícito)
        match = re.search(r'\b(\w+)\s*=\s*.*\.ToArray\(\)', stripped)
        if match:
            # Filtrar falsos positivos: que no sea dentro de una lambda ya
            if '=>' not in stripped[:match.start()]:
                results.append((match.group(1), line_num, 'toarray'))
                continue
                
        # Patrón 5: params arrays o arrays como parámetros - no aplicar (no son variables locales)
    
    return results


def find_contains_in_lambda(method_content: str, method_start_line: int, array_vars: Set[str]) -> List[Tuple[int, str, str]]:
    """
    Busca uso de <var>.Contains( dentro de lambdas.
    Retorna lista de (line_number, variable_used, context_line).
    """
    results = []
    lines = method_content.split('\n')
    
    for idx, line in enumerate(lines):
        line_num = method_start_line + idx
        stripped = line.strip()
        
        # Buscar patrones de lambda: => o delegate { }
        # En LINQ a EF, típicamente: .Where(x => ...), .Any(x => ...), etc.
        
        for var in array_vars:
            # Patrón: var.Contains(  (dentro de una lambda)
            # Buscar que esté precedido por => o esté en una línea que tenga =>
            pattern = rf'\b{re.escape(var)}\s*\.\s*Contains\s*\('
            if re.search(pattern, stripped):
                # Verificar que estamos en contexto de lambda
                # Heurística: la línea tiene => o la línea anterior tiene =>
                # o estamos dentro de un .Where/.Any/.Count/FirstOrDefault/etc.
                context_lines = '\n'.join(lines[max(0, idx-2):idx+1])
                if (re.search(r'=>', context_lines) or 
                    re.search(r'\.(Where|Any|Count|FirstOrDefault|SingleOrDefault|All|Exists)\s*\(', context_lines)):
                    results.append((line_num, var, stripped))
    
    return results


def check_file(filepath: Path) -> List[Tuple[int, str, str]]:
    """
    Revisa un archivo .cs y retorna lista de hallazgos:
    (line_number, variable_name, suggestion)
    """
    findings = []
    
    try:
        content = filepath.read_text(encoding='utf-8')
    except Exception as e:
        print(f"Advertencia: No se pudo leer {filepath}: {e}", file=sys.stderr)
        return findings
    
    methods = extract_methods(content)
    
    for method_start, method_end, method_content in methods:
        # Encontrar arrays en este método
        arrays = find_array_declarations(method_content, method_start)
        if not arrays:
            continue
            
        array_var_names = {var for var, _, _ in arrays}
        
        # Buscar .Contains() en lambdas usando esas variables
        contains_usages = find_contains_in_lambda(method_content, method_start, array_var_names)
        
        for line_num, var, context in contains_usages:
            suggestion = f"Enumerable.Contains({var}, ...)"
            findings.append((line_num, var, suggestion, context.strip()))
    
    return findings


def main():
    src_root = Path("src")
    if not src_root.exists():
        print("Error: No existe directorio src/", file=sys.stderr)
        sys.exit(2)
    
    cs_files = find_cs_files(src_root)
    all_findings = []
    
    for cs_file in cs_files:
        findings = check_file(cs_file)
        for line_num, var, suggestion, context in findings:
            rel_path = cs_file.relative_to(Path.cwd())
            print(f"{rel_path}:{line_num}: Variable array '{var}' usada en .Contains() dentro de lambda")
            print(f"  Contexto: {context}")
            print(f"  Sugerencia: Cambiar a {suggestion} (using System.Linq;)")
            print()
            all_findings.append((str(rel_path), line_num, var))
    
    if all_findings:
        print(f"Total hallazgos: {len(all_findings)}")
        sys.exit(1)
    else:
        print("OK: No se detectaron usos de array.Contains() en lambdas LINQ a EF")
        sys.exit(0)


if __name__ == "__main__":
    main()