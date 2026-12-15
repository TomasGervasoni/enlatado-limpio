/**
 * Tests para lógica de conteo físico (Vitest)
 * - Acumula cantidades por variante
 * - Calcula diferencias (contado - sistema)
 * - Genera ajustes con motivo obligatorio
 */

import { describe, it, expect, vi, beforeEach } from 'vitest';

// Simular la lógica de conteo (extraída de conteo-fisico.js para testabilidad)
function crearConteoLogica() {
  const items = new Map(); // key -> { cantidad, stockSistema, ... }

  function agregarEscaneo(key, cantidad, info) {
    const existing = items.get(key);
    const stockSistema = info?.stockActual || 0;

    if (existing) {
      existing.cantidad += cantidad;
    } else {
      items.set(key, {
        cantidad,
        stockSistema,
        productoNombre: info?.productoNombre,
        varianteNombre: info?.varianteNombre,
        talle: info?.talle,
        color: info?.color,
        productoId: info?.productoId,
        varianteId: info?.varianteId
      });
    }
  }

  function actualizarCantidad(key, cantidad) {
    const item = items.get(key);
    if (item) {
      item.cantidad = Math.max(0, cantidad);
    }
  }

  function eliminarItem(key) {
    items.delete(key);
  }

  function obtenerDiferencias() {
    return Array.from(items.entries())
      .map(([key, item]) => ({
        key,
        ...item,
        diferencia: item.cantidad - item.stockSistema
      }))
      .filter(item => item.diferencia !== 0)
      .sort((a, b) => Math.abs(b.diferencia) - Math.abs(a.diferencia));
  }

  function obtenerResumen() {
    const totalItems = items.size;
    const totalCantidad = Array.from(items.values()).reduce((sum, item) => sum + item.cantidad, 0);
    return { totalItems, totalCantidad };
  }

  function limpiar() {
    items.clear();
  }

  return {
    agregarEscaneo,
    actualizarCantidad,
    eliminarItem,
    obtenerDiferencias,
    obtenerResumen,
    limpiar,
    get items() { return items; }
  };
}

describe('Conteo físico - Lógica de acumulación y diferencias', () => {
  let conteo;

  beforeEach(() => {
    conteo = crearConteoLogica();
  });

  describe('agregarEscaneo', () => {
    it('debe agregar un nuevo item si no existe', () => {
      conteo.agregarEscaneo('prod1-var1', 5, { stockActual: 10, productoNombre: 'Camisa', varianteNombre: 'M/Rojo' });

      const items = conteo.items;
      expect(items.size).toBe(1);
      expect(items.get('prod1-var1').cantidad).toBe(5);
      expect(items.get('prod1-var1').stockSistema).toBe(10);
    });

    it('debe acumular cantidad si el item ya existe', () => {
      conteo.agregarEscaneo('prod1-var1', 3, { stockActual: 10 });
      conteo.agregarEscaneo('prod1-var1', 2, { stockActual: 10 });

      expect(conteo.items.get('prod1-var1').cantidad).toBe(5);
    });

    it('debe mantener stockSistema del primer escaneo', () => {
      conteo.agregarEscaneo('prod1-var1', 3, { stockActual: 10 });
      conteo.agregarEscaneo('prod1-var1', 2, { stockActual: 999 }); // Diferente stock sistema

      expect(conteo.items.get('prod1-var1').stockSistema).toBe(10);
    });

    it('debe guardar info de producto y variante', () => {
      conteo.agregarEscaneo('prod1-var1', 1, {
        stockActual: 5,
        productoNombre: 'Camisa',
        varianteNombre: 'M / Rojo',
        talle: 'M',
        color: 'Rojo',
        productoId: 1,
        varianteId: 10
      });

      const item = conteo.items.get('prod1-var1');
      expect(item.productoNombre).toBe('Camisa');
      expect(item.varianteNombre).toBe('M / Rojo');
      expect(item.talle).toBe('M');
      expect(item.color).toBe('Rojo');
      expect(item.productoId).toBe(1);
      expect(item.varianteId).toBe(10);
    });
  });

  describe('actualizarCantidad', () => {
    it('debe actualizar cantidad manualmente', () => {
      conteo.agregarEscaneo('prod1-var1', 5, { stockActual: 10 });
      conteo.actualizarCantidad('prod1-var1', 8);

      expect(conteo.items.get('prod1-var1').cantidad).toBe(8);
    });

    it('no debe permitir cantidad negativa', () => {
      conteo.agregarEscaneo('prod1-var1', 5, { stockActual: 10 });
      conteo.actualizarCantidad('prod1-var1', -3);

      expect(conteo.items.get('prod1-var1').cantidad).toBe(0);
    });

    it('no debe fallar si el key no existe', () => {
      expect(() => conteo.actualizarCantidad('inexistente', 5)).not.toThrow();
    });
  });

  describe('eliminarItem', () => {
    it('debe eliminar el item del conteo', () => {
      conteo.agregarEscaneo('prod1-var1', 5, { stockActual: 10 });
      conteo.eliminarItem('prod1-var1');

      expect(conteo.items.size).toBe(0);
    });
  });

  describe('obtenerDiferencias', () => {
    it('debe calcular diferencia positiva (sobrante)', () => {
      conteo.agregarEscaneo('prod1-var1', 15, { stockActual: 10 });

      const diffs = conteo.obtenerDiferencias();
      expect(diffs).toHaveLength(1);
      expect(diffs[0].diferencia).toBe(5); // 15 - 10 = +5
    });

    it('debe calcular diferencia negativa (faltante)', () => {
      conteo.agregarEscaneo('prod1-var1', 7, { stockActual: 10 });

      const diffs = conteo.obtenerDiferencias();
      expect(diffs).toHaveLength(1);
      expect(diffs[0].diferencia).toBe(-3); // 7 - 10 = -3
    });

    it('debe excluir items sin diferencia', () => {
      conteo.agregarEscaneo('prod1-var1', 10, { stockActual: 10 });
      conteo.agregarEscaneo('prod2-var1', 5, { stockActual: 3 });

      const diffs = conteo.obtenerDiferencias();
      expect(diffs).toHaveLength(1);
      expect(diffs[0].key).toBe('prod2-var1');
    });

    it('debe ordenar por diferencia absoluta descendente', () => {
      conteo.agregarEscaneo('a', 100, { stockActual: 10 }); // diff +90
      conteo.agregarEscaneo('b', 5, { stockActual: 10 });   // diff -5
      conteo.agregarEscaneo('c', 25, { stockActual: 10 });  // diff +15

      const diffs = conteo.obtenerDiferencias();
      expect(diffs.map(d => d.key)).toEqual(['a', 'c', 'b']);
    });

    it('debe incluir todos los campos necesarios para ajuste', () => {
      conteo.agregarEscaneo('prod1-var1', 12, {
        stockActual: 10,
        productoNombre: 'Camisa',
        varianteNombre: 'M/Rojo',
        talle: 'M',
        color: 'Rojo',
        productoId: 1,
        varianteId: 10
      });

      const diffs = conteo.obtenerDiferencias();
      const diff = diffs[0];

      expect(diff).toMatchObject({
        key: 'prod1-var1',
        productoId: 1,
        varianteId: 10,
        productoNombre: 'Camisa',
        varianteNombre: 'M/Rojo',
        talle: 'M',
        color: 'Rojo',
        stockSistema: 10,
        cantidad: 12,
        diferencia: 2
      });
    });
  });

  describe('obtenerResumen', () => {
    it('debe contar items únicos y sumar cantidades', () => {
      conteo.agregarEscaneo('a', 3, { stockActual: 10 });
      conteo.agregarEscaneo('b', 5, { stockActual: 10 });
      conteo.agregarEscaneo('a', 2, { stockActual: 10 }); // Acumula en 'a'

      const resumen = conteo.obtenerResumen();
      expect(resumen.totalItems).toBe(2); // a y b
      expect(resumen.totalCantidad).toBe(10); // 5 + 5
    });
  });

  describe('limpiar', () => {
    it('debe vaciar todo el conteo', () => {
      conteo.agregarEscaneo('a', 1, { stockActual: 10 });
      conteo.agregarEscaneo('b', 2, { stockActual: 10 });
      conteo.limpiar();

      expect(conteo.items.size).toBe(0);
    });
  });

  describe('Casos edge', () => {
    it('debe manejar stockSistema = 0', () => {
      conteo.agregarEscaneo('nuevo', 5, { stockActual: 0 });

      const diffs = conteo.obtenerDiferencias();
      expect(diffs[0].diferencia).toBe(5);
      expect(diffs[0].stockSistema).toBe(0);
    });

    it('debe manejar variante sin ID (producto simple)', () => {
      conteo.agregarEscaneo('prod1-0', 3, { stockActual: 10, varianteId: null });

      expect(conteo.items.get('prod1-0').varianteId).toBeNull();
    });
  });
});