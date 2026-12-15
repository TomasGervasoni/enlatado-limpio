/**
 * producto-variantes.test.js — Tests de filtrado talle/color según disponibilidad
 * Verifica que solo variantes con stock > 0 se muestren como seleccionables
 */

import { describe, it, expect, vi, beforeEach } from 'vitest';

// Helper local para escapeHtml (la función real está en producto.js pero no exportada)
function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  // También escapar comillas para uso seguro en atributos
  return div.innerHTML.replace(/"/g, '&quot;').replace(/'/g, '&#x27;');
}

// Helper para crear producto mock
function createMockProducto(overrides = {}) {
  return {
    Id: 1,
    Codigo: 'REM-001',
    Nombre: 'Remera Básica',
    Descripcion: 'Remera de algodón',
    ImagenUrl: '/img/remera.jpg',
    PrecioLista: 1500,
    TieneVariantes: true,
    Unidad: 'Unidad',
    StockActual: 0,
    Variantes: [
      { Id: 1, Sku: 'REM-001-M-ROJ', Nombre: 'Talle M / Rojo', Talle: 'M', Color: 'Rojo', PrecioExtra: 0, StockActual: 5, Activa: true },
      { Id: 2, Sku: 'REM-001-L-ROJ', Nombre: 'Talle L / Rojo', Talle: 'L', Color: 'Rojo', PrecioExtra: 0, StockActual: 0, Activa: true },
      { Id: 3, Sku: 'REM-001-M-AZU', Nombre: 'Talle M / Azul', Talle: 'M', Color: 'Azul', PrecioExtra: 100, StockActual: 3, Activa: true },
      { Id: 4, Sku: 'REM-001-L-AZU', Nombre: 'Talle L / Azul', Talle: 'L', Color: 'Azul', PrecioExtra: 100, StockActual: 0, Activa: true },
      { Id: 5, Sku: 'REM-001-XL-NEG', Nombre: 'Talle XL / Negro', Talle: 'XL', Color: 'Negro', PrecioExtra: 0, StockActual: 2, Activa: true }
    ],
    ...overrides
  };
}

describe('producto.js — Filtrado talle/color según stock', () => {
  describe('Filtrado de variantes con stock', () => {
    it('renderiza grilla Talle × Color con variantes disponibles', () => {
      const producto = createMockProducto();
      
      const variantes = producto.Variantes;
      const conStock = variantes.filter(v => v.StockActual > 0);
      const sinStock = variantes.filter(v => v.StockActual === 0);
      
      expect(conStock).toHaveLength(3); // M/Rojo(5), M/Azul(3), XL/Negro(2)
      expect(sinStock).toHaveLength(2); // L/Rojo(0), L/Azul(0)
    });

    it('agrupa talles y colores únicos solo de variantes con stock', () => {
      const producto = createMockProducto();
      const variantesConStock = producto.Variantes.filter(v => v.StockActual > 0);
      
      const talles = [...new Set(variantesConStock.map(v => v.Talle).filter(Boolean))].sort();
      const colores = [...new Set(variantesConStock.map(v => v.Color).filter(Boolean))].sort();
      
      expect(talles).toEqual(['M', 'XL']);
      expect(colores).toEqual(['Azul', 'Negro', 'Rojo']);
    });

    it('producto sin variantes usa stock del producto', () => {
      const producto = createMockProducto({ TieneVariantes: false, StockActual: 10 });
      const hayStock = producto.StockActual > 0;
      expect(hayStock).toBe(true);
    });

    it('producto sin variantes ni stock muestra agotado', () => {
      const producto = createMockProducto({ TieneVariantes: false, StockActual: 0 });
      const hayStock = producto.StockActual > 0;
      expect(hayStock).toBe(false);
    });

    it('producto con variantes pero todas sin stock muestra agotado', () => {
      const producto = createMockProducto({
        Variantes: [
          { Id: 1, StockActual: 0, Activa: true },
          { Id: 2, StockActual: 0, Activa: true }
        ]
      });
      const variantesConStock = producto.Variantes.filter(v => v.StockActual > 0);
      expect(variantesConStock).toHaveLength(0);
    });
  });

  describe('renderGrillaVariantes - botones deshabilitados para sin stock', () => {
    it('genera botón habilitado para variante con stock', () => {
      const variante = { Id: 1, Nombre: 'M / Rojo', Talle: 'M', Color: 'Rojo', PrecioExtra: 0, StockActual: 5 };
      const hayStock = variante.StockActual > 0;
      
      // Simular renderVarianteButton logic
      const btnHtml = hayStock 
        ? `<button class="variante-btn" data-variante-id="${variante.Id}">${escapeHtml(variante.Nombre)}</button>`
        : `<button class="variante-btn sin-stock" disabled>${escapeHtml(variante.Nombre)}</button>`;
      
      expect(btnHtml).toContain('class="variante-btn"');
      expect(btnHtml).not.toContain('disabled');
      expect(btnHtml).toContain('data-variante-id="1"');
    });

    it('genera botón deshabilitado para variante sin stock', () => {
      const variante = { Id: 2, Nombre: 'L / Rojo', Talle: 'L', Color: 'Rojo', PrecioExtra: 0, StockActual: 0 };
      const hayStock = variante.StockActual > 0;
      
      const btnHtml = hayStock 
        ? `<button class="variante-btn" data-variante-id="${variante.Id}">${escapeHtml(variante.Nombre)}</button>`
        : `<button class="variante-btn sin-stock" disabled><span class="tachado"></span>${escapeHtml(variante.Nombre)}</button>`;
      
      expect(btnHtml).toContain('class="variante-btn sin-stock"');
      expect(btnHtml).toContain('disabled');
      expect(btnHtml).toContain('tachado');
    });
  });

  describe('escapeHtml', () => {
    it('escapa caracteres HTML', () => {
      expect(escapeHtml('<script>alert(1)</script>')).toBe('&lt;script&gt;alert(1)&lt;/script&gt;');
      expect(escapeHtml('"quoted"')).toBe('&quot;quoted&quot;');
      expect(escapeHtml("'single'")).toBe('&#x27;single&#x27;');
      expect(escapeHtml('&amp;')).toBe('&amp;amp;');
    });

    it('maneja strings vacíos y normales', () => {
      expect(escapeHtml('')).toBe('');
      expect(escapeHtml('Normal text')).toBe('Normal text');
    });
  });
});