/**
 * cart.js — Carrito de compras persistido en localStorage
 * Sin datos personales sensibles. Solo: productoId, varianteId, cantidad, precio, nombre, imagen.
 * 
 * Estructura en localStorage:
 * {
 *   "items": [
 *     { "productoId": 1, "varianteId": 5, "cantidad": 2, "precioUnitario": 1500, "productoNombre": "Remera", "varianteNombre": "Talle M / Rojo", "imagenUrl": "..." }
 *   ],
 *   "updatedAt": "2026-12-14T10:30:00.000Z"
 * }
 */

const STORAGE_KEY = 'tienda_carrito';
const listeners = new Set();

/**
 * Obtiene el carrito actual (siempre array)
 */
function getCart() {
  try {
    const data = localStorage.getItem(STORAGE_KEY);
    if (!data) return { items: [], updatedAt: null };
    const parsed = JSON.parse(data);
    return { items: parsed.items || [], updatedAt: parsed.updatedAt || null };
  } catch {
    return { items: [], updatedAt: null };
  }
}

/**
 * Guarda el carrito y notifica listeners
 */
function saveCart(items) {
  const data = {
    items,
    updatedAt: new Date().toISOString()
  };
  localStorage.setItem(STORAGE_KEY, JSON.stringify(data));
  notifyListeners();
}

/**
 * Notifica a todos los listeners
 */
function notifyListeners() {
  const { items } = getCart();
  for (const listener of listeners) {
    listener(items);
  }
}

/**
 * API pública del carrito
 */
export const cart = {
  /**
   * Obtiene items actuales
   * @returns {Array}
   */
  getItems() {
    return getCart().items;
  },
  
  /**
   * Suscribe a cambios del carrito
   * @param {Function} listener - Recibe array de items
   * @returns {Function} cleanup
   */
  subscribe(listener) {
    listeners.add(listener);
    // Notificar estado actual inmediatamente
    listener(getCart().items);
    return () => listeners.delete(listener);
  },
  
  /**
   * Agrega o suma cantidad a un item
   * @param {Object} item - { productoId, varianteId?, cantidad, precioUnitario, productoNombre, varianteNombre?, imagenUrl? }
   */
  add(item) {
    const { items } = getCart();
    const key = `${item.productoId}:${item.varianteId || 0}`;
    const existingIndex = items.findIndex(i => `${i.productoId}:${i.varianteId || 0}` === key);
    
    if (existingIndex >= 0) {
      items[existingIndex].cantidad += item.cantidad;
    } else {
      items.push({
        productoId: item.productoId,
        varianteId: item.varianteId || null,
        cantidad: item.cantidad,
        precioUnitario: item.precioUnitario,
        productoNombre: item.productoNombre,
        varianteNombre: item.varianteNombre || null,
        imagenUrl: item.imagenUrl || null
      });
    }
    
    saveCart(items);
  },
  
  /**
   * Actualiza cantidad de un item (0 = elimina)
   * @param {number} productoId 
   * @param {number|null} varianteId 
   * @param {number} cantidad 
   */
  setCantidad(productoId, varianteId, cantidad) {
    const { items } = getCart();
    const key = `${productoId}:${varianteId || 0}`;
    const index = items.findIndex(i => `${i.productoId}:${i.varianteId || 0}` === key);
    
    if (index >= 0) {
      if (cantidad <= 0) {
        items.splice(index, 1);
      } else {
        items[index].cantidad = cantidad;
      }
      saveCart(items);
    }
  },
  
  /**
   * Elimina un item
   */
  remove(productoId, varianteId) {
    this.setCantidad(productoId, varianteId, 0);
  },
  
  /**
   * Vacía el carrito
   */
  clear() {
    saveCart([]);
  },
  
  /**
   * Calcula total
   * @returns {number}
   */
  getTotal() {
    const { items } = getCart();
    return items.reduce((sum, item) => sum + item.precioUnitario * item.cantidad, 0);
  },
  
  /**
   * Cuenta total de unidades
   * @returns {number}
   */
  getCount() {
    const { items } = getCart();
    return items.reduce((sum, item) => sum + item.cantidad, 0);
  },
  
  /**
   * Prepara items para el checkout (formato PedidoItemRequest)
   * @returns {Array}
   */
  toCheckoutItems() {
    const { items } = getCart();
    return items.map(item => ({
      ProductoId: item.productoId,
      VarianteId: item.varianteId,
      Cantidad: item.cantidad,
      PrecioUnitario: item.precioUnitario
    }));
  },
  
  /**
   * Verifica si hay stock suficiente para todos los items (comparando con stock actual del catálogo)
   * Útil antes de ir a checkout
   * @param {Object} stockMap - { "productoId:varianteId": stockDisponible }
   * @returns {Array} Items sin stock suficiente
   */
  checkStock(stockMap) {
    const { items } = getCart();
    return items.filter(item => {
      const key = `${item.productoId}:${item.varianteId || 0}`;
      const disponible = stockMap[key] ?? 0;
      return item.cantidad > disponible;
    });
  }
};

/**
 * Formatea precio en pesos argentinos
 * @param {number} amount 
 * @returns {string}
 */
export function formatPrice(amount) {
  return new Intl.NumberFormat('es-AR', {
    style: 'currency',
    currency: 'ARS',
    minimumFractionDigits: 2
  }).format(amount);
}