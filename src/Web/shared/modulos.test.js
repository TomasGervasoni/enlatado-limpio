import { describe, it, expect, beforeEach } from 'vitest';
import { setModulosApagados, moduloActivo, rutaPermitida, ocultarAccesosApagados, MODULO_DE_RUTA } from './modulos.js';

describe('módulos apagados', () => {
  beforeEach(() => setModulosApagados([]));

  it('con todo encendido, todas las rutas están permitidas', () => {
    for (const r of Object.keys(MODULO_DE_RUTA)) expect(rutaPermitida(r)).toBe(true);
  });

  it('una ruta de un módulo apagado no está permitida (entrada directa por dirección)', () => {
    setModulosApagados(['Compras']);
    expect(rutaPermitida('#/ingreso')).toBe(false);
    expect(rutaPermitida('#/productos')).toBe(true);
    expect(moduloActivo('compras')).toBe(false);
  });

  it('quita links y botones que llevan a pantallas apagadas', () => {
    setModulosApagados(['Compras', 'Productos']);
    document.body.innerHTML = `
      <a href="#/ingreso">Ingreso</a><a href="#/productos">Productos</a><a href="#/reportes">Reportes</a>
      <button id="agregarIngresoBtn">Agregar</button><button id="verProductosBtn">Ver</button>
      <button data-ruta="#/productos">X</button><button id="otro">Otro</button>`;
    ocultarAccesosApagados(document.body);
    expect(document.querySelector('a[href="#/ingreso"]')).toBeNull();
    expect(document.querySelector('a[href="#/productos"]')).toBeNull();
    expect(document.querySelector('#agregarIngresoBtn')).toBeNull();
    expect(document.querySelector('#verProductosBtn')).toBeNull();
    expect(document.querySelector('[data-ruta="#/productos"]')).toBeNull();
    expect(document.querySelector('a[href="#/reportes"]')).not.toBeNull();
    expect(document.querySelector('#otro')).not.toBeNull();
  });
});
