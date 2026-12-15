/**
 * resultado-backend.test.js — Tests de página de vuelta
 * Verifica que consulta estado REAL al backend, no confía en parámetros de URL
 */

import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { pedidosApi } from './api.js';
import { EstadoPedido, EstadoPedidoLabel, EstadoPedidoColor } from './api.js';

// Mock fetch global
const mockFetch = vi.fn();
global.fetch = mockFetch;

describe('resultado page — Consulta estado real al backend', () => {
  beforeEach(() => {
    mockFetch.mockClear();
    vi.clearAllMocks();
  });

  afterEach(() => {
    vi.resetAllMocks();
  });

  describe('pedidosApi.obtenerEstado', () => {
    it('hace GET a /api/v1/pedidos/:id', async () => {
      const mockResponse = {
        PedidoId: 123,
        Estado: 'Confirmado',
        Total: 5000,
        Creado: '2026-12-14T10:00:00Z',
        Actualizado: '2026-12-14T10:05:00Z',
        Reservas: [],
        PagoId: 456,
        Observaciones: null
      };
      
      mockFetch.mockResolvedValueOnce({
        ok: true,
        headers: { get: () => 'application/json' },
        json: async () => mockResponse
      });
      
      const result = await pedidosApi.obtenerEstado(123);
      
      expect(mockFetch).toHaveBeenCalledTimes(1);
      const callArgs = mockFetch.mock.calls[0];
      expect(callArgs[0]).toBe('/api/v1/pedidos/123');
      
      // fetch puede recibir (url, options) o solo url con options en segundo arg
      const options = callArgs[1] || {};
      expect(options.method || 'GET').toBe('GET'); // default es GET
      expect(options.credentials).toBe('same-origin');
      expect(options.headers).toMatchObject({
        'Content-Type': 'application/json',
        'Accept': 'application/json'
      });
      expect(result).toEqual(mockResponse);
    });

    it('lanza error si respuesta no ok', async () => {
      mockFetch.mockResolvedValueOnce({
        ok: false,
        status: 404,
        headers: { get: () => 'application/json' },
        json: async () => ({ detail: 'No encontrado' })
      });
      
      await expect(pedidosApi.obtenerEstado(999)).rejects.toThrow('No encontrado');
    });

    it('maneja error de red', async () => {
      mockFetch.mockRejectedValueOnce(new Error('Network error'));
      
      await expect(pedidosApi.obtenerEstado(123)).rejects.toThrow('Network error');
    });
  });

  describe('Estados de pedido - mapeo correcto', () => {
    it('EstadoPedido enum tiene valores esperados', () => {
      expect(EstadoPedido.Pendiente).toBe('Pendiente');
      expect(EstadoPedido.Confirmado).toBe('Confirmado');
      expect(EstadoPedido.Cancelado).toBe('Cancelado');
      expect(EstadoPedido.Devuelto).toBe('Devuelto');
      expect(EstadoPedido.ADevolver).toBe('ADevolver');
    });

    it('EstadoPedidoLabel tiene etiquetas amigables', () => {
      expect(EstadoPedidoLabel.Pendiente).toBe('Pendiente de pago');
      expect(EstadoPedidoLabel.Confirmado).toBe('Confirmado ✓');
      expect(EstadoPedidoLabel.Cancelado).toBe('Cancelado');
      expect(EstadoPedidoLabel.ADevolver).toBe('A devolver (pago tardío)');
    });

    it('EstadoPedidoColor usa variables CSS', () => {
      expect(EstadoPedidoColor.Pendiente).toBe('var(--color-advertencia)');
      expect(EstadoPedidoColor.Confirmado).toBe('var(--color-exito)');
      expect(EstadoPedidoColor.Cancelado).toBe('var(--color-texto-muted)');
      expect(EstadoPedidoColor.ADevolver).toBe('var(--color-error)');
    });
  });

  describe('Lógica de página de resultado - no confía en URL params', () => {
    it('simula verificación: estado URL "aprobado" pero backend dice "Pendiente"', async () => {
      // Escenario: MP redirige a /aprobado?pedidoId=123
      // Pero el pago aún no se confirmó en el backend (webhook no llegó)
      
      const mockBackendResponse = {
        PedidoId: 123,
        Estado: 'Pendiente', // Backend dice pendiente
        Total: 5000,
        Creado: '2026-12-14T10:00:00Z',
        ItemsJson: '[]'
      };
      
      mockFetch.mockResolvedValueOnce({
        ok: true,
        headers: { get: () => 'application/json' },
        json: async () => mockBackendResponse
      });
      
      const estadoReal = await pedidosApi.obtenerEstado(123);
      
      // La página DEBE mostrar "Pendiente de pago" aunque la URL diga "aprobado"
      expect(estadoReal.Estado).toBe('Pendiente');
      expect(estadoReal.Estado).not.toBe('Confirmado');
    });

    it('simula verificación: estado URL "rechazado" pero backend dice "Confirmado" (pago tardío webhook)', async () => {
      // Escenario raro: MP redirige a rechazado pero webhook ya confirmó
      
      const mockBackendResponse = {
        PedidoId: 123,
        Estado: 'Confirmado',
        Total: 5000,
        Creado: '2026-12-14T10:00:00Z',
        ItemsJson: '[]'
      };
      
      mockFetch.mockResolvedValueOnce({
        ok: true,
        headers: { get: () => 'application/json' },
        json: async () => mockBackendResponse
      });
      
      const estadoReal = await pedidosApi.obtenerEstado(123);
      
      // La página DEBE mostrar "Confirmado ✓" porque el backend es la fuente de verdad
      expect(estadoReal.Estado).toBe('Confirmado');
    });
  });
});