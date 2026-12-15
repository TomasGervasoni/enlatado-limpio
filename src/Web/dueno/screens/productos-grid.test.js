/**
 * Tests para armado de grilla talle × color (Vitest)
 * - Genera matriz completa de combinaciones
 * - Mapea variantes existentes a celdas
 * - Identifica celdas vacías para crear nuevas variantes
 */

import { describe, it, expect, vi, beforeEach } from 'vitest';

// Lógica extraída de productos.js para testabilidad
function construirGrillaTalleColor(variantes, tallesConfig, coloresConfig) {
  // tallesConfig y coloresConfig son arrays ordenados de strings
  const talles = tallesConfig.length > 0 ? [...tallesConfig] : ['Único'];
  const colores = coloresConfig.length > 0 ? [...coloresConfig] : ['Único'];

  // Mapa de variantes existentes: "talle|color" -> variante
  const variantesMap = new Map();
  variantes.forEach(v => {
    const key = `${v.talle || 'Único'}|${v.color || 'Único'}`;
    variantesMap.set(key, v);
  });

  // Construir grilla
  const grilla = talles.map(talle => {
    const fila = { talle, celdas: [] };
    colores.forEach(color => {
      const key = `${talle}|${color}`;
      const existente = variantesMap.get(key);
      fila.celdas.push({
        talle,
        color,
        key,
        existe: !!existente,
        variante: existente || null
      });
    });
    return fila;
  });

  return { talles, colores, grilla };
}

function obtenerVariantesParaCrear(grilla) {
  return grilla.flatMap(fila =>
    fila.celdas
      .filter(c => !c.existe)
      .map(c => ({ talle: c.talle, color: c.color }))
  );
}

function obtenerVariantesExistentes(grilla) {
  return grilla.flatMap(fila =>
    fila.celdas
      .filter(c => c.existe)
      .map(c => c.variante)
  );
}

function validarVariantesFormulario(formData, grilla) {
  const errores = [];
  const variantes = [];

  grilla.forEach(fila => {
    fila.celdas.forEach(celda => {
      const sku = formData.get(`sku_${celda.key}`)?.trim();
      const precioExtra = parseFloat(formData.get(`precioExtra_${celda.key}`) || 0);
      const stockMinimo = parseInt(formData.get(`stockMinimo_${celda.key}`) || 3);
      const activa = formData.get(`activa_${celda.key}`) === 'on';

      if (celda.existe) {
        // Variante existente: validar si se modificó
        variantes.push({
          id: celda.variante.id,
          sku: sku || celda.variante.sku,
          precioExtra: isNaN(precioExtra) ? celda.variante.precioExtra : precioExtra,
          stockMinimo: isNaN(stockMinimo) ? celda.variante.stockMinimo : stockMinimo,
          activa
        });
      } else {
        // Celda vacía: si tiene SKU, crear nueva; si no, ignorar
        if (sku && sku.length > 0) {
          variantes.push({
            id: null, // Nuevo
            sku,
            nombre: `${celda.talle} / ${celda.color}`,
            atributos: { talle: celda.talle, color: celda.color },
            precioExtra: isNaN(precioExtra) ? 0 : precioExtra,
            stockMinimo: isNaN(stockMinimo) ? 3 : stockMinimo,
            activa
          });
        } else if (sku === '') {
          // SKU explícitamente vacío -> error
          errores.push({ celda: celda.key, error: 'SKU requerido para nueva variante' });
        }
        // Si sku es null/undefined, no se crea (ignorado silenciosamente)
      }
    });
  });

  return { variantes, errores };
}

describe('Grilla Talle × Color - Lógica de armado', () => {
  const variantesEjemplo = [
    { id: 1, sku: 'CAM-M-ROJ', talle: 'M', color: 'Rojo', precioExtra: 0, stockMinimo: 3, activa: true },
    { id: 2, sku: 'CAM-L-AZU', talle: 'L', color: 'Azul', precioExtra: 500, stockMinimo: 2, activa: true },
    { id: 3, sku: 'CAM-S-VER', talle: 'S', color: 'Verde', precioExtra: 0, stockMinimo: 5, activa: false }
  ];

  describe('construirGrillaTalleColor', () => {
    it('debe crear grilla con talles y colores configurados', () => {
      const { talles, colores, grilla } = construirGrillaTalleColor(
        variantesEjemplo,
        ['S', 'M', 'L'],
        ['Rojo', 'Azul', 'Verde']
      );

      expect(talles).toEqual(['S', 'M', 'L']);
      expect(colores).toEqual(['Rojo', 'Azul', 'Verde']);
      expect(grilla).toHaveLength(3);
      expect(grilla[0].talle).toBe('S');
      expect(grilla[0].celdas).toHaveLength(3);
    });

    it('debe marcar celdas existentes correctamente', () => {
      const { grilla } = construirGrillaTalleColor(
        variantesEjemplo,
        ['S', 'M', 'L'],
        ['Rojo', 'Azul', 'Verde']
      );

      // M (fila 1), Rojo (col 0) -> existe
      const celdaMRojo = grilla[1].celdas.find(c => c.color === 'Rojo');
      expect(celdaMRojo.existe).toBe(true);
      expect(celdaMRojo.variante.id).toBe(1);
      expect(celdaMRojo.variante.sku).toBe('CAM-M-ROJ');

      // L, Azul -> existe
      const celdaLAzul = grilla[2].celdas.find(c => c.color === 'Azul');
      expect(celdaLAzul.existe).toBe(true);
      expect(celdaLAzul.variante.id).toBe(2);
    });

    it('debe marcar celdas vacías para nuevas variantes', () => {
      const { grilla } = construirGrillaTalleColor(
        variantesEjemplo,
        ['S', 'M', 'L'],
        ['Rojo', 'Azul', 'Verde']
      );

      // S, Rojo -> NO existe (solo S/Verde existe)
      const celdaSRojo = grilla[0].celdas.find(c => c.color === 'Rojo');
      expect(celdaSRojo.existe).toBe(false);
      expect(celdaSRojo.variante).toBeNull();

      // M, Azul -> NO existe
      const celdaMAzul = grilla[1].celdas.find(c => c.color === 'Azul');
      expect(celdaMAzul.existe).toBe(false);
    });

    it('debe usar "Único" como fallback si no hay talles/colores configurados', () => {
      const { talles, colores, grilla } = construirGrillaTalleColor(
        [{ id: 1, talle: null, color: null, sku: 'CAM-UNI' }],
        [], [],
      );

      expect(talles).toEqual(['Único']);
      expect(colores).toEqual(['Único']);
      expect(grilla).toHaveLength(1);
      expect(grilla[0].celdas).toHaveLength(1);
      expect(grilla[0].celdas[0].existe).toBe(true);
    });

    it('debe mantener el orden de talles y colores dado', () => {
      const { grilla } = construirGrillaTalleColor(
        [],
        ['XL', 'L', 'M', 'S'], // Orden descendente
        ['Negro', 'Blanco', 'Gris'] // Orden personalizado
      );

      expect(grilla.map(f => f.talle)).toEqual(['XL', 'L', 'M', 'S']);
      expect(grilla[0].celdas.map(c => c.color)).toEqual(['Negro', 'Blanco', 'Gris']);
    });
  });

  describe('obtenerVariantesParaCrear', () => {
    it('debe listar solo celdas sin variante existente', () => {
      const { grilla } = construirGrillaTalleColor(
        variantesEjemplo,
        ['S', 'M', 'L'],
        ['Rojo', 'Azul', 'Verde']
      );

      const paraCrear = obtenerVariantesParaCrear(grilla);
      // Total 9 celdas - 3 existentes = 6 para crear
      expect(paraCrear).toHaveLength(6);

      // Verificar que no incluye las existentes
      const keysExistentes = ['M|Rojo', 'L|Azul', 'S|Verde'];
      paraCrear.forEach(v => {
        const key = `${v.talle}|${v.color}`;
        expect(keysExistentes).not.toContain(key);
      });
    });
  });

  describe('obtenerVariantesExistentes', () => {
    it('debe devolver solo variantes que existen en la grilla', () => {
      const { grilla } = construirGrillaTalleColor(
        variantesEjemplo,
        ['S', 'M', 'L'],
        ['Rojo', 'Azul', 'Verde']
      );

      const existentes = obtenerVariantesExistentes(grilla);
      expect(existentes).toHaveLength(3);
      expect(existentes.map(v => v.id).sort()).toEqual([1, 2, 3]);
    });
  });

  describe('validarVariantesFormulario', () => {
    it('debe validar variantes existentes y nuevas', () => {
      const { grilla } = construirGrillaTalleColor(
        variantesEjemplo,
        ['S', 'M', 'L'],
        ['Rojo', 'Azul', 'Verde']
      );

      // Simular FormData con datos para existente y nueva
      const formData = new Map();
      // Existente M/Rojo - cambiar precioExtra
      formData.set('precioExtra_M|Rojo', '1000');
      formData.set('stockMinimo_M|Rojo', '5');
      formData.set('activa_M|Rojo', 'on');
      // Nueva S/Rojo - crear
      formData.set('sku_S|Rojo', 'CAM-S-ROJ');
      formData.set('precioExtra_S|Rojo', '0');
      formData.set('stockMinimo_S|Rojo', '3');
      formData.set('activa_S|Rojo', 'on');
      // L/Verde vacío - no se crea

      const mockFormData = {
        get: (key) => formData.get(key) || null
      };

      const { variantes, errores } = validarVariantesFormulario(mockFormData, grilla);

      expect(errores).toHaveLength(0);
      // Debe tener 4 variantes: 3 existentes + 1 nueva
      expect(variantes).toHaveLength(4);

      // Verificar existente actualizada
      const mRojo = variantes.find(v => v.id === 1);
      expect(mRojo.precioExtra).toBe(1000);
      expect(mRojo.stockMinimo).toBe(5);
      expect(mRojo.activa).toBe(true);

      // Verificar nueva creada
      const nueva = variantes.find(v => v.id === null);
      expect(nueva).toBeDefined();
      expect(nueva.sku).toBe('CAM-S-ROJ');
      expect(nueva.nombre).toBe('S / Rojo');
      expect(nueva.atributos).toEqual({ talle: 'S', color: 'Rojo' });
    });

    it('debe reportar error si nueva variante no tiene SKU', () => {
      const { grilla } = construirGrillaTalleColor(
        [],
        ['M'],
        ['Rojo']
      );

      const formData = new Map();
      // SKU vacío (string vacío) - get() devuelve '' que es falsy
      formData.set('sku_M|Rojo', '');

      const mockFormData = { get: (key) => formData.get(key) };
      const { variantes, errores } = validarVariantesFormulario(mockFormData, grilla);

      expect(errores).toHaveLength(1);
      expect(errores[0].celda).toBe('M|Rojo');
      expect(errores[0].error).toContain('SKU requerido');
      expect(variantes).toHaveLength(0);
    });

    it('debe ignorar celdas vacías sin SKU', () => {
      const { grilla } = construirGrillaTalleColor(
        [],
        ['S', 'M'],
        ['Rojo', 'Azul']
      );

      const formData = new Map();
      // Solo S/Rojo con SKU
      formData.set('sku_S|Rojo', 'CAM-S-ROJ');

      const mockFormData = { get: (key) => formData.get(key) || null };
      const { variantes, errores } = validarVariantesFormulario(mockFormData, grilla);

      expect(errores).toHaveLength(0);
      expect(variantes).toHaveLength(1);
      expect(variantes[0].sku).toBe('CAM-S-ROJ');
    });

    it('debe usar valores por defecto para precioExtra y stockMinimo si no se proveen', () => {
      const { grilla } = construirGrillaTalleColor(
        [],
        ['M'],
        ['Rojo']
      );

      const formData = new Map();
      formData.set('sku_M|Rojo', 'CAM-M-ROJ');
      // Sin precioExtra ni stockMinimo

      const mockFormData = { get: (key) => formData.get(key) || null };
      const { variantes } = validarVariantesFormulario(mockFormData, grilla);

      expect(variantes[0].precioExtra).toBe(0);
      expect(variantes[0].stockMinimo).toBe(3);
    });
  });

  describe('Casos edge', () => {
    it('debe manejar variante con talle pero sin color', () => {
      const variantes = [{ id: 1, talle: 'M', color: null, sku: 'CAM-M' }];
      const { grilla } = construirGrillaTalleColor(variantes, ['M'], ['Único']);

      expect(grilla[0].celdas[0].existe).toBe(true);
      expect(grilla[0].celdas[0].variante.talle).toBe('M');
    });

    it('debe manejar variante con color pero sin talle', () => {
      const variantes = [{ id: 1, talle: null, color: 'Rojo', sku: 'CAM-ROJ' }];
      const { grilla } = construirGrillaTalleColor(variantes, ['Único'], ['Rojo']);

      expect(grilla[0].celdas[0].existe).toBe(true);
      expect(grilla[0].celdas[0].variante.color).toBe('Rojo');
    });

    it('debe manejar talles/colores con caracteres especiales', () => {
      const { grilla } = construirGrillaTalleColor(
        [],
        ['XS', '2XL', '3XL'],
        ['Rosa Viejo', 'Azul Marino']
      );

      expect(grilla).toHaveLength(3);
      expect(grilla[0].celdas[0].key).toBe('XS|Rosa Viejo');
      expect(grilla[2].celdas[1].key).toBe('3XL|Azul Marino');
    });
  });
});