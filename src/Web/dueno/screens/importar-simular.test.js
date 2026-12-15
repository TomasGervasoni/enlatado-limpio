/**
 * Tests para parseo de respuesta de "simular" importación (Vitest)
 * - Estructura de respuesta ImportacionResultado
 * - Filas con errores y sin errores
 * - Cálculo de totales
 * - Detección de filas para crear vs actualizar
 */

import { describe, it, expect, vi, beforeEach } from 'vitest';

// Tipos simulados (basados en Operaciones.cs)
const ImportacionSimulacionResultado = {
  // EsNuevo: true = crea nuevo, false = actualiza existente
  // ProductoId: ID si ya existe
  // VarianteId: ID si ya existe
  // ProductoNombre: nombre
  // Talle: talle o null
  // Color: color o null
  // Accion: "CrearProducto" | "CrearVariante" | "ActualizarProducto" | "ActualizarVariante"
  // Error: null si OK, mensaje si falla
};

const ImportacionResultado = {
  // Filas: ImportacionSimulacionResultado[]
  // TotalFilas: number
  // FilasOk: number
  // FilasError: number
  // ModoSimular: boolean
};

function parsearRespuestaSimulacion(response) {
  // Validar estructura básica
  if (!response || typeof response !== 'object') {
    throw new Error('Respuesta inválida: no es un objeto');
  }

  if (!Array.isArray(response.filas)) {
    throw new Error('Respuesta inválida: faltan filas');
  }

  const filas = response.filas.map((fila, index) => ({
    ...fila,
    filaIndex: index,
    filaNumero: index + 1,
    tieneError: !!fila.error,
    esNueva: fila.esNuevo === true,
    accion: fila.accion || (fila.esNuevo ? 'Crear' : 'Actualizar')
  }));

  const filasOk = filas.filter(f => !f.tieneError).length;
  const filasError = filas.filter(f => f.tieneError).length;
  const totalFilas = filas.length;

  const porAccion = filas.reduce((acc, f) => {
    acc[f.accion] = (acc[f.accion] || 0) + 1;
    return acc;
  }, {});

  const productosNuevos = filas.filter(f => f.esNueva && f.accion === 'CrearProducto' && !f.tieneError).length;
  const productosActualizados = filas.filter(f => !f.esNueva && f.accion === 'ActualizarProducto' && !f.tieneError).length;
  const variantesNuevas = filas.filter(f => f.esNueva && f.accion === 'CrearVariante' && !f.tieneError).length;
  const variantesActualizadas = filas.filter(f => !f.esNueva && f.accion === 'ActualizarVariante' && !f.tieneError).length;

  return {
    filas,
    totalFilas,
    filasOk,
    filasError,
    modoSimular: response.modoSimular === true,
    porAccion,
    resumen: {
      productosNuevos,
      productosActualizados,
      variantesNuevas,
      variantesActualizadas
    },
    errores: filas.filter(f => f.tieneError).map(f => ({
      fila: f.filaNumero,
      producto: f.productoNombre,
      talle: f.talle,
      color: f.color,
      error: f.error
    }))
  };
}

function validarRespuestaParaAplicar(parseado) {
  const advertencias = [];
  const errores = [];

  if (parseado.filasError === parseado.totalFilas) {
    errores.push('Todas las filas tienen errores. No se puede aplicar.');
  }

  if (parseado.filasError > 0) {
    advertencias.push(`${parseado.filasError} fila(s) con errores serán ignoradas al aplicar.`);
  }

  if (parseado.filasOk === 0) {
    errores.push('No hay filas válidas para aplicar.');
  }

  // Verificar duplicados de SKU en filas nuevas
  const skusNuevos = parseado.filas
    .filter(f => f.esNueva && !f.tieneError && f.varianteId === null)
    .map(f => f.variante?.sku || f.productoNombre)
    .filter(Boolean);

  const skusDuplicados = skusNuevos.filter((sku, i) => skusNuevos.indexOf(sku) !== i);
  if (skusDuplicados.length > 0) {
    advertencias.push(`SKUs duplicados en filas nuevas: ${[...new Set(skusDuplicados)].join(', ')}`);
  }

  return { valido: errores.length === 0, errores, advertencias };
}

describe('Importación - Parseo de respuesta "simular"', () => {
  const respuestaExitosa = {
    filas: [
      {
        esNuevo: true,
        productoId: null,
        varianteId: null,
        productoNombre: 'Camisa Manga Corta',
        talle: 'M',
        color: 'Rojo',
        accion: 'CrearProducto',
        error: null
      },
      {
        esNuevo: true,
        productoId: 1,
        varianteId: null,
        productoNombre: 'Camisa Manga Corta',
        talle: 'L',
        color: 'Azul',
        accion: 'CrearVariante',
        error: null
      },
      {
        esNuevo: false,
        productoId: 2,
        varianteId: 5,
        productoNombre: 'Pantalón',
        talle: '32',
        color: 'Negro',
        accion: 'ActualizarVariante',
        error: null
      },
      {
        esNuevo: false,
        productoId: 3,
        varianteId: null,
        productoNombre: 'Zapatillas',
        talle: null,
        color: null,
        accion: 'ActualizarProducto',
        error: null
      }
    ],
    totalFilas: 4,
    filasOk: 4,
    filasError: 0,
    modoSimular: true
  };

  const respuestaConErrores = {
    filas: [
      {
        esNuevo: true,
        productoId: null,
        varianteId: null,
        productoNombre: 'Camisa OK',
        talle: 'M',
        color: 'Rojo',
        accion: 'CrearProducto',
        error: null
      },
      {
        esNuevo: true,
        productoId: null,
        varianteId: null,
        productoNombre: 'Camisa Error',
        talle: 'L',
        color: 'Azul',
        accion: 'CrearProducto',
        error: 'SKU duplicado en archivo'
      },
      {
        esNuevo: false,
        productoId: 999,
        varianteId: null,
        productoNombre: 'Producto Inexistente',
        talle: null,
        color: null,
        accion: 'ActualizarProducto',
        error: 'Producto no encontrado'
      }
    ],
    totalFilas: 3,
    filasOk: 1,
    filasError: 2,
    modoSimular: true
  };

  describe('parsearRespuestaSimulacion', () => {
    it('debe parsear respuesta exitosa correctamente', () => {
      const parseado = parsearRespuestaSimulacion(respuestaExitosa);

      expect(parseado.totalFilas).toBe(4);
      expect(parseado.filasOk).toBe(4);
      expect(parseado.filasError).toBe(0);
      expect(parseado.modoSimular).toBe(true);
    });

    it('debe parsear respuesta con errores correctamente', () => {
      const parseado = parsearRespuestaSimulacion(respuestaConErrores);

      expect(parseado.totalFilas).toBe(3);
      expect(parseado.filasOk).toBe(1);
      expect(parseado.filasError).toBe(2);
    });

    it('debe agregar filaIndex y filaNumero a cada fila', () => {
      const parseado = parsearRespuestaSimulacion(respuestaExitosa);

      parseado.filas.forEach((fila, i) => {
        expect(fila.filaIndex).toBe(i);
        expect(fila.filaNumero).toBe(i + 1);
      });
    });

    it('debe detectar tieneError correctamente', () => {
      const parseado = parsearRespuestaSimulacion(respuestaConErrores);

      expect(parseado.filas[0].tieneError).toBe(false);
      expect(parseado.filas[1].tieneError).toBe(true);
      expect(parseado.filas[2].tieneError).toBe(true);
    });

    it('debe clasificar acciones por tipo', () => {
      const parseado = parsearRespuestaSimulacion(respuestaExitosa);

      expect(parseado.porAccion.CrearProducto).toBe(1);
      expect(parseado.porAccion.CrearVariante).toBe(1);
      expect(parseado.porAccion.ActualizarVariante).toBe(1);
      expect(parseado.porAccion.ActualizarProducto).toBe(1);
    });

    it('debe calcular resumen de productos/variantes nuevos y actualizados', () => {
      const parseado = parsearRespuestaSimulacion(respuestaExitosa);

      expect(parseado.resumen.productosNuevos).toBe(1); // 1 CrearProducto
      expect(parseado.resumen.variantesNuevas).toBe(1); // 1 CrearVariante
      expect(parseado.resumen.productosActualizados).toBe(1); // 1 ActualizarProducto
      expect(parseado.resumen.variantesActualizadas).toBe(1); // 1 ActualizarVariante
    });

    it('debe extraer lista de errores con detalles', () => {
      const parseado = parsearRespuestaSimulacion(respuestaConErrores);

      expect(parseado.errores).toHaveLength(2);
      expect(parseado.errores[0]).toMatchObject({
        fila: 2,
        producto: 'Camisa Error',
        talle: 'L',
        color: 'Azul',
        error: 'SKU duplicado en archivo'
      });
      expect(parseado.errores[1]).toMatchObject({
        fila: 3,
        producto: 'Producto Inexistente',
        error: 'Producto no encontrado'
      });
    });

    it('debe lanzar error en respuesta inválida', () => {
      expect(() => parsearRespuestaSimulacion(null)).toThrow('Respuesta inválida');
      expect(() => parsearRespuestaSimulacion({})).toThrow('faltan filas');
      expect(() => parsearRespuestaSimulacion({ filas: 'no-array' })).toThrow('filas');
    });
  });

  describe('validarRespuestaParaAplicar', () => {
    it('debe validar respuesta sin errores como válida', () => {
      const parseado = parsearRespuestaSimulacion(respuestaExitosa);
      const validacion = validarRespuestaParaAplicar(parseado);

      expect(validacion.valido).toBe(true);
      expect(validacion.errores).toHaveLength(0);
    });

    it('debe rechazar si todas las filas tienen errores', () => {
      const todasConError = {
        ...respuestaConErrores,
        filas: respuestaConErrores.filas.map(f => ({ ...f, error: 'Error' })),
        filasOk: 0,
        filasError: 3
      };
      const parseado = parsearRespuestaSimulacion(todasConError);
      const validacion = validarRespuestaParaAplicar(parseado);

      expect(validacion.valido).toBe(false);
      expect(validacion.errores).toContain('Todas las filas tienen errores. No se puede aplicar.');
    });

    it('debe rechazar si no hay filas válidas', () => {
      const sinFilasOk = {
        filas: [
          { esNuevo: true, productoNombre: 'A', error: 'Error 1' },
          { esNuevo: true, productoNombre: 'B', error: 'Error 2' }
        ],
        totalFilas: 2,
        filasOk: 0,
        filasError: 2,
        modoSimular: true
      };
      const parseado = parsearRespuestaSimulacion(sinFilasOk);
      const validacion = validarRespuestaParaAplicar(parseado);

      expect(validacion.valido).toBe(false);
      expect(validacion.errores).toContain('No hay filas válidas para aplicar.');
    });

    it('debe advertir si hay filas con errores', () => {
      const parseado = parsearRespuestaSimulacion(respuestaConErrores);
      const validacion = validarRespuestaParaAplicar(parseado);

      expect(validacion.valido).toBe(true); // Tiene 1 fila OK
      expect(validacion.advertencias).toContain('2 fila(s) con errores serán ignoradas al aplicar.');
    });

    it('debe detectar SKUs duplicados en filas nuevas', () => {
      const conSkusDuplicados = {
        filas: [
          { esNuevo: true, productoNombre: 'Camisa', varianteId: null, accion: 'CrearVariante', error: null },
          { esNuevo: true, productoNombre: 'Camisa', varianteId: null, accion: 'CrearVariante', error: null },
          { esNuevo: true, productoNombre: 'Pantalón', varianteId: null, accion: 'CrearVariante', error: null }
        ],
        totalFilas: 3,
        filasOk: 3,
        filasError: 0,
        modoSimular: true
      };
      const parseado = parsearRespuestaSimulacion(conSkusDuplicados);
      const validacion = validarRespuestaParaAplicar(parseado);

      expect(validacion.valido).toBe(true);
      expect(validacion.advertencias.some(a => a.includes('SKUs duplicados'))).toBe(true);
    });
  });

  describe('Casos edge', () => {
    it('debe manejar fila sin accion (inferir desde esNuevo)', () => {
      const respuesta = {
        filas: [
          { esNuevo: true, productoNombre: 'Nuevo', error: null },
          { esNuevo: false, productoNombre: 'Existente', error: null }
        ],
        totalFilas: 2,
        filasOk: 2,
        filasError: 0,
        modoSimular: true
      };
      const parseado = parsearRespuestaSimulacion(respuesta);

      expect(parseado.filas[0].accion).toBe('Crear');
      expect(parseado.filas[1].accion).toBe('Actualizar');
    });

    it('debe manejar varianteId null vs número', () => {
      const respuesta = {
        filas: [
          { esNuevo: true, varianteId: null, productoNombre: 'A', accion: 'CrearVariante', error: null },
          { esNuevo: true, varianteId: 5, productoNombre: 'B', accion: 'CrearProducto', error: null },
          { esNuevo: false, varianteId: null, productoNombre: 'C', accion: 'ActualizarProducto', error: null },
          { esNuevo: false, varianteId: 10, productoNombre: 'D', accion: 'ActualizarVariante', error: null }
        ],
        totalFilas: 4,
        filasOk: 4,
        filasError: 0,
        modoSimular: true
      };
      const parseado = parsearRespuestaSimulacion(respuesta);

      // variantesNuevas = esNuevo + accion === 'CrearVariante'
      expect(parseado.resumen.variantesNuevas).toBe(1); // Solo A
      // variantesActualizadas = !esNuevo + accion === 'ActualizarVariante'
      expect(parseado.resumen.variantesActualizadas).toBe(1); // Solo D
    });

    it('debe manejar arrays vacíos', () => {
      const respuestaVacia = {
        filas: [],
        totalFilas: 0,
        filasOk: 0,
        filasError: 0,
        modoSimular: true
      };
      const parseado = parsearRespuestaSimulacion(respuestaVacia);

      expect(parseado.totalFilas).toBe(0);
      expect(parseado.filasOk).toBe(0);
      expect(parseado.filasError).toBe(0);
      expect(parseado.filas).toHaveLength(0);
    });
  });
});