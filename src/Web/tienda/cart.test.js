/**
 * cart.test.js — Tests del carrito (localStorage)
 * Vitest + jsdom
 */

import { describe, it, expect, beforeEach, vi, afterEach } from 'vitest';
import { cart, formatPrice } from './cart.js';

// Mock localStorage
const localStorageMock = (() => {
  let store = {};
  return {
    getItem: vi.fn((key) => store[key] || null),
    setItem: vi.fn((key, value) => { store[key] = value; }),
    removeItem: vi.fn((key) => { delete store[key]; }),
    clear: vi.fn(() => { store = {}; }),
    _reset: () => { store = {}; }
  };
})();

Object.defineProperty(window, 'localStorage', { value: localStorageMock, writable: true });

describe('cart.js — Carrito de compras', () => {
  beforeEach(() => {
    localStorageMock._reset();
    localStorageMock.getItem.mockClear();
    localStorageMock.setItem.mockClear();
    localStorageMock.removeItem.mockClear();
    localStorageMock.clear.mockClear();
    vi.clearAllMocks();
  });

  describe('getItems / subscribe', () => {
    it('devuelve array vacío al inicio', () => {
      expect(cart.getItems()).toEqual([]);
    });

    it('notifica cambios via subscribe', () => {
      const listener = vi.fn();
      const unsubscribe = cart.subscribe(listener);
      
      // Se notifica estado inicial
      expect(listener).toHaveBeenCalledWith([]);
      
      cart.add({ productoId: 1, cantidad: 1, precioUnitario: 100, productoNombre: 'Test' });
      expect(listener).toHaveBeenCalledTimes(2);
      expect(listener).toHaveBeenLastCalledWith([
        expect.objectContaining({ productoId: 1, cantidad: 1 })
      ]);
      
      unsubscribe();
      cart.add({ productoId: 2, cantidad: 1, precioUnitario: 100, productoNombre: 'Test2' });
      expect(listener).toHaveBeenCalledTimes(2); // No más llamadas tras unsubscribe
    });
  });

  describe('add', () => {
    it('agrega item nuevo', () => {
      cart.add({ productoId: 1, varianteId: null, cantidad: 2, precioUnitario: 1500, productoNombre: 'Remera' });
      expect(cart.getItems()).toHaveLength(1);
      expect(cart.getItems()[0]).toMatchObject({ productoId: 1, cantidad: 2, precioUnitario: 1500 });
    });

    it('suma cantidad si mismo producto+variante', () => {
      cart.add({ productoId: 1, varianteId: 5, cantidad: 1, precioUnitario: 100, productoNombre: 'P1' });
      cart.add({ productoId: 1, varianteId: 5, cantidad: 2, precioUnitario: 100, productoNombre: 'P1' });
      expect(cart.getItems()).toHaveLength(1);
      expect(cart.getItems()[0].cantidad).toBe(3);
    });

    it('distingue por varianteId', () => {
      cart.add({ productoId: 1, varianteId: 5, cantidad: 1, precioUnitario: 100, productoNombre: 'P1' });
      cart.add({ productoId: 1, varianteId: 6, cantidad: 1, precioUnitario: 100, productoNombre: 'P1' });
      expect(cart.getItems()).toHaveLength(2);
    });

    it('persiste en localStorage', () => {
      cart.add({ productoId: 1, cantidad: 1, precioUnitario: 100, productoNombre: 'Test' });
      expect(localStorageMock.setItem).toHaveBeenCalledWith('tienda_carrito', expect.stringContaining('"productoId":1'));
    });
  });

  describe('setCantidad / remove', () => {
    beforeEach(() => {
      cart.add({ productoId: 1, varianteId: null, cantidad: 2, precioUnitario: 100, productoNombre: 'Test' });
    });

    it('actualiza cantidad', () => {
      cart.setCantidad(1, null, 5);
      expect(cart.getItems()[0].cantidad).toBe(5);
    });

    it('elimina si cantidad <= 0', () => {
      cart.setCantidad(1, null, 0);
      expect(cart.getItems()).toHaveLength(0);
    });

    it('remove elimina el item', () => {
      cart.remove(1, null);
      expect(cart.getItems()).toHaveLength(0);
    });
  });

  describe('clear', () => {
    it('vacía el carrito', () => {
      cart.add({ productoId: 1, cantidad: 1, precioUnitario: 100, productoNombre: 'Test' });
      cart.clear();
      expect(cart.getItems()).toEqual([]);
    });
  });

  describe('getTotal / getCount', () => {
    it('calcula total y cantidad', () => {
      cart.add({ productoId: 1, cantidad: 2, precioUnitario: 1500, productoNombre: 'A' });
      cart.add({ productoId: 2, cantidad: 1, precioUnitario: 2000, productoNombre: 'B' });
      
      expect(cart.getTotal()).toBe(5000); // 2*1500 + 1*2000
      expect(cart.getCount()).toBe(3);    // 2 + 1
    });

    it('devuelve 0 si vacío', () => {
      expect(cart.getTotal()).toBe(0);
      expect(cart.getCount()).toBe(0);
    });
  });

  describe('toCheckoutItems', () => {
    it('convierte a formato PedidoItemRequest', () => {
      cart.add({ productoId: 1, varianteId: 5, cantidad: 2, precioUnitario: 1500, productoNombre: 'Test' });
      const items = cart.toCheckoutItems();
      
      expect(items).toHaveLength(1);
      expect(items[0]).toEqual({
        ProductoId: 1,
        VarianteId: 5,
        Cantidad: 2,
        PrecioUnitario: 1500
      });
    });

    it('VarianteId null si no hay variante', () => {
      cart.add({ productoId: 1, varianteId: null, cantidad: 1, precioUnitario: 100, productoNombre: 'Test' });
      expect(cart.toCheckoutItems()[0].VarianteId).toBeNull();
    });
  });

  describe('checkStock', () => {
    beforeEach(() => {
      cart.add({ productoId: 1, varianteId: 5, cantidad: 3, precioUnitario: 100, productoNombre: 'Test' });
      cart.add({ productoId: 2, varianteId: null, cantidad: 1, precioUnitario: 100, productoNombre: 'Test2' });
    });

    it('detecta items sin stock suficiente', () => {
      const stockMap = { '1:5': 2, '2:0': 5 }; // producto 1 variante 5: stock 2 (pedidos 3), producto 2: stock 5 (pedidos 1)
      const sinStock = cart.checkStock(stockMap);
      
      expect(sinStock).toHaveLength(1);
      expect(sinStock[0].productoId).toBe(1);
      expect(sinStock[0].varianteId).toBe(5);
    });

    it('devuelve vacío si hay stock para todo', () => {
      const stockMap = { '1:5': 10, '2:0': 5 };
      expect(cart.checkStock(stockMap)).toHaveLength(0);
    });
  });
});

describe('formatPrice', () => {
  it('formatea en pesos argentinos', () => {
    expect(formatPrice(1500)).toContain('$');
    expect(formatPrice(1500)).toContain('1.500,00');
  });

  it('maneja decimales', () => {
    expect(formatPrice(1500.50)).toContain('1.500,50');
  });

  it('maneja cero', () => {
    expect(formatPrice(0)).toContain('0,00');
  });
});