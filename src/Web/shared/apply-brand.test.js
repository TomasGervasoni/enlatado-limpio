/**
 * Tests para apply-brand.js (Vitest + jsdom)
 * Verifica que marca.json se aplica correctamente a variables CSS
 */

import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { applyBrand, loadAndApplyBrand, onBrandReady, BRAND_TO_CSS_MAP } from './apply-brand.js';

// Mock fetch para loadAndApplyBrand
global.fetch = vi.fn();

describe('apply-brand.js - Aplicación de marca a CSS variables', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    // Limpiar variables CSS custom properties
    document.documentElement.style.cssText = '';
    // Reset fetch mock
    global.fetch.mockReset();
  });
  
  afterEach(() => {
    vi.useRealTimers();
  });
  
  describe('BRAND_TO_CSS_MAP', () => {
    it('mapea todas las claves esperadas de marca.json a variables CSS', () => {
      // Verificar que el mapa tiene las claves principales
      expect(BRAND_TO_CSS_MAP['colores.primario']).toBe('--color-primario');
      expect(BRAND_TO_CSS_MAP['colores.fondo']).toBe('--color-fondo');
      expect(BRAND_TO_CSS_MAP['fuente.familia']).toBe('--fuente-familia');
      expect(BRAND_TO_CSS_MAP['espaciado.base']).toBe('--espacio-base');
      expect(BRAND_TO_CSS_MAP['radio.md']).toBe('--radio-md');
      expect(BRAND_TO_CSS_MAP['sombra.md']).toBe('--sombra-md');
      expect(BRAND_TO_CSS_MAP['transicion.normal']).toBe('--transicion-normal');
      expect(BRAND_TO_CSS_MAP['breakpoints.tablet']).toBe('--bp-tablet');
    });
  });
  
  describe('applyBrand', () => {
    const marcaValida = {
      nombre: 'Mi Tienda',
      nombreCorto: 'Tienda',
      logo: { svg: '/logo.svg', alt: 'Logo Mi Tienda' },
      colores: {
        primario: '#ff0000',
        primarioHover: '#cc0000',
        primarioClaro: '#ffe6e6',
        secundario: '#666666',
        secundarioHover: '#555555',
        fondo: '#ffffff',
        fondoAlt: '#f5f5f5',
        texto: '#111111',
        textoMuted: '#888888',
        borde: '#dddddd',
        exito: '#00aa00',
        exitoFondo: '#e6ffe6',
        advertencia: '#ffaa00',
        advertenciaFondo: '#fff8e6',
        error: '#dd0000',
        errorFondo: '#ffe6e6'
      },
      fuente: {
        familia: "'CustomFont', sans-serif",
        tamanoBase: '1rem',
        tamanoPequeño: '0.875rem',
        tamanoGrande: '1.25rem'
      },
      espaciado: {
        base: '0.5rem',
        xs: '0.25rem',
        sm: '0.5rem',
        md: '1rem',
        lg: '1.5rem',
        xl: '2rem',
        xxl: '3rem'
      },
      radio: {
        sm: '0.25rem',
        md: '0.5rem',
        lg: '1rem',
        full: '9999px'
      },
      sombra: {
        sm: '0 1px 2px rgba(0,0,0,0.05)',
        md: '0 4px 6px rgba(0,0,0,0.1)',
        lg: '0 10px 15px rgba(0,0,0,0.1)'
      },
      transicion: {
        rapida: '100ms ease',
        normal: '200ms ease',
        lenta: '300ms ease'
      },
      breakpoints: {
        movil: '480px',
        tablet: '768px',
        desktop: '1024px'
      }
    };
    
    it('aplica todas las variables CSS del mapa', () => {
      const result = applyBrand(marcaValida);
      
      expect(result.applied).toBe(Object.keys(BRAND_TO_CSS_MAP).length);
      
      // Verificar algunas variables clave
      expect(document.documentElement.style.getPropertyValue('--color-primario')).toBe('#ff0000');
      expect(document.documentElement.style.getPropertyValue('--color-fondo')).toBe('#ffffff');
      expect(document.documentElement.style.getPropertyValue('--fuente-familia')).toBe("'CustomFont', sans-serif");
      expect(document.documentElement.style.getPropertyValue('--espacio-base')).toBe('0.5rem');
      expect(document.documentElement.style.getPropertyValue('--radio-md')).toBe('0.5rem');
    });
    
    it('dispara evento brand:applied con detalle', () => {
      const eventSpy = vi.fn();
      document.addEventListener('brand:applied', eventSpy);
      
      applyBrand(marcaValida);
      
      expect(eventSpy).toHaveBeenCalledTimes(1);
      expect(eventSpy).toHaveBeenCalledWith(expect.objectContaining({
        detail: expect.objectContaining({
          marca: marcaValida,
          applied: expect.any(Number)
        })
      }));
    });
    
    it('actualiza logo img con data-brand-logo', () => {
      const img = document.createElement('img');
      img.setAttribute('data-brand-logo', 'true');
      document.body.appendChild(img);
      
      applyBrand(marcaValida);
      
      expect(img.src).toContain('/logo.svg');
      expect(img.alt).toBe('Logo Mi Tienda');
    });
    
    it('actualiza document.title y meta application-name', () => {
      const meta = document.createElement('meta');
      meta.name = 'application-name';
      document.head.appendChild(meta);
      
      applyBrand(marcaValida);
      
      expect(document.title).toBe('Mi Tienda');
      expect(meta.content).toBe('Mi Tienda');
    });
    
    it('ignora propiedades undefined/null sin romper', () => {
      const marcaIncompleta = {
        colores: { primario: '#ff0000' }, // Solo una propiedad
        fuente: {}
      };
      
      const result = applyBrand(marcaIncompleta);
      
      expect(result.applied).toBe(1); // Solo primario
      expect(document.documentElement.style.getPropertyValue('--color-primario')).toBe('#ff0000');
    });
    
    it('convierte valores no-string a string', () => {
      const marcaConNumeros = {
        colores: { primario: 123 }, // número en vez de string
        espaciado: { base: 8 } // número
      };
      
      applyBrand(marcaConNumeros);
      
      expect(document.documentElement.style.getPropertyValue('--color-primario')).toBe('123');
      expect(document.documentElement.style.getPropertyValue('--espacio-base')).toBe('8');
    });
  });
  
  describe('loadAndApplyBrand', () => {
    it('carga marca.json y la aplica', async () => {
      const marcaMock = {
        nombre: 'Test Store',
        colores: { primario: '#00ff00', fondo: '#fff' },
        fuente: { familia: 'sans-serif' },
        espaciado: { base: '1rem' },
        radio: { md: '0.5rem' },
        sombra: { md: '0 1px' },
        transicion: { normal: '200ms' },
        breakpoints: { tablet: '768px' }
      };
      
      global.fetch.mockResolvedValueOnce({
        ok: true,
        json: () => Promise.resolve(marcaMock)
      });
      
      const result = await loadAndApplyBrand();
      
      expect(global.fetch).toHaveBeenCalledWith(expect.stringContaining('marca.json'), { cache: 'no-cache' });
      expect(result.applied).toBeGreaterThan(0);
      expect(document.documentElement.style.getPropertyValue('--color-primario')).toBe('#00ff00');
    });
    
    it('maneja error de fetch sin romper la app', async () => {
      global.fetch.mockRejectedValueOnce(new Error('Network error'));
      
      const result = await loadAndApplyBrand();
      
      expect(result.applied).toBe(0);
      expect(result.error).toBeDefined();
      
      // Debe disparar evento brand:error
      const errorSpy = vi.fn();
      document.addEventListener('brand:error', errorSpy);
      await loadAndApplyBrand();
      expect(errorSpy).toHaveBeenCalled();
    });
    
    it('maneja respuesta HTTP error', async () => {
      global.fetch.mockResolvedValueOnce({
        ok: false,
        status: 404
      });
      
      const result = await loadAndApplyBrand();
      
      expect(result.applied).toBe(0);
      expect(result.error).toBeDefined();
    });
  });
  
  describe('onBrandReady', () => {
    it('ejecuta callback cuando se dispara brand:applied', () => {
      const callback = vi.fn();
      const cleanup = onBrandReady(callback);
      
      // Simular evento
      document.dispatchEvent(new CustomEvent('brand:applied', { 
        detail: { marca: { nombre: 'Test' }, applied: 10 } 
      }));
      
      expect(callback).toHaveBeenCalledWith({ marca: { nombre: 'Test' }, applied: 10 });
      
      // Cleanup remueve listener
      cleanup();
      callback.mockClear();
      document.dispatchEvent(new CustomEvent('brand:applied', { detail: {} }));
      expect(callback).not.toHaveBeenCalled();
    });
  });
});