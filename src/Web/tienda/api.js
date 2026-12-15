/**
 * api.js — Cliente API para la tienda (endpoints públicos AllowAnonymous)
 * Usa fetch nativo, compatible con CSP, sin dependencias externas.
 * 
 * Endpoints usados:
 * - GET  /api/v1/pedidos/catalogo?page=&pageSize=&q=       → Lista paginada
 * - GET  /api/v1/pedidos/catalogo/buscar?q=&limite=        → Búsqueda simple
 * - GET  /api/v1/pedidos/catalogo/:id                      → Detalle con variantes
 * - POST /api/v1/pedidos/checkout                          → Iniciar checkout (crea reservas)
 * - POST /api/v1/pedidos/:id/preferencia-mp                → Crear preferencia MP
 * - GET  /api/v1/pedidos/:id                               → Estado real del pedido
 * - POST /api/v1/pedidos/:id/cancelar                      → Cancelar pedido
 */

const BASE = '/api/v1/pedidos';

/**
 * Request genérica con manejo de errores en español
 */
// El servidor responde en camelCase y las páginas de la tienda leen PascalCase (Data, Id, Nombre...): se normaliza acá.
export function aPascal(v) {
  if (Array.isArray(v)) return v.map(aPascal);
  if (v && typeof v === 'object') {
    return Object.fromEntries(Object.entries(v).map(([k, x]) => [k.charAt(0).toUpperCase() + k.slice(1), aPascal(x)]));
  }
  return v;
}

async function request(path, options = {}) {
  const url = `${BASE}${path}`;
  const response = await fetch(url, {
    ...options,
    headers: {
      'Content-Type': 'application/json',
      'Accept': 'application/json',
      ...options.headers
    },
    credentials: 'same-origin'
  });
  
  const contentType = response.headers.get('content-type') || '';
  const isJson = contentType.includes('application/json');
  const data = isJson ? await response.json().catch(() => null) : await response.text().catch(() => null);
  
  if (response.ok) {
    return isJson ? aPascal(data) : data;
  }
  
  // Construir mensaje de error amigable
  let message = 'Error desconocido';
  if (data) {
    if (data.detail) message = data.detail;
    else if (data.title) message = data.title;
    else if (data.message) message = data.message;
    else if (typeof data === 'string') message = data;
  } else if (response.status === 404) {
    message = 'No encontrado';
  } else if (response.status === 409) {
    message = data?.detail || 'Conflicto: el recurso cambió, intentá de nuevo';
  } else if (response.status >= 500) {
    message = 'Error del servidor. Intentá más tarde.';
  }
  
  const error = new Error(message);
  error.status = response.status;
  error.data = data;
  throw error;
}

/**
 * Catálogo público
 */
export const catalogoApi = {
  /**
   * Lista productos paginada
   * @param {Object} opts - { page, pageSize, q }
   * @returns {Promise<{Data, Page, PageSize, TotalItems, TotalPages}>}
   */
  async listar({ page = 1, pageSize = 20, q = '' } = {}) {
    const params = new URLSearchParams();
    params.set('page', page);
    params.set('pageSize', pageSize);
    if (q) params.set('q', q);
    return request(`/catalogo?${params.toString()}`);
  },
  
  /**
   * Búsqueda simple (para autocomplete, máx 10)
   * @param {string} q - Término de búsqueda
   * @param {number} limite - Máximo resultados (default 10)
   * @returns {Promise<Array>}
   */
  async buscar(q, limite = 10) {
    const params = new URLSearchParams();
    params.set('q', q);
    params.set('limite', limite);
    return request(`/catalogo/buscar?${params.toString()}`);
  },
  
  /**
   * Detalle de producto con variantes y stock
   * @param {number} id - Producto ID
   * @returns {Promise<Object>} { Id, Codigo, Nombre, ..., Variantes: [{ Id, Sku, Nombre, Talle, Color, PrecioExtra, StockActual }] }
   */
  async detalle(id) {
    return request(`/catalogo/${id}`);
  }
};

/**
 * Checkout y pedidos
 */
export const pedidosApi = {
  /**
   * Inicia checkout: crea Pedido + ReservasStock (15 min)
   * @param {Array} items - [{ ProductoId, Cantidad, PrecioUnitario, VarianteId? }]
   * @returns {Promise<{ PedidoId, Reservas, VenceUtc, Total }>}
   */
  async iniciarCheckout(items) {
    return request('/checkout', {
      method: 'POST',
      body: JSON.stringify({ Items: items })
    });
  },
  
  /**
   * Crea preferencia MercadoPago para un pedido pendiente
   * @param {number} pedidoId 
   * @returns {Promise<{ InitPoint, SandboxInitPoint, PreferenceId }>}
   */
  async crearPreferenciaMP(pedidoId) {
    return request(`/${pedidoId}/preferencia-mp`, { method: 'POST' });
  },
  
  /**
   * Obtiene estado REAL del pedido (nunca confiar en URL params)
   * @param {number} pedidoId 
   * @returns {Promise<{ PedidoId, Estado, Total, Creado, Actualizado, Reservas, PagoId, Observaciones }>}
   */
  async obtenerEstado(pedidoId) {
    return request(`/${pedidoId}`);
  },
  
  /**
   * Cancela un pedido pendiente (libera reservas)
   * @param {number} pedidoId 
   */
  async cancelar(pedidoId) {
    return request(`/${pedidoId}/cancelar`, { method: 'POST' });
  }
};

/**
 * Estados de pedido (para UI)
 */
export const EstadoPedido = {
  Pendiente: 'Pendiente',
  Confirmado: 'Confirmado',
  Cancelado: 'Cancelado',
  Devuelto: 'Devuelto',
  ADevolver: 'ADevolver'
};

/**
 * Etiquetas amigables para estados
 */
export const EstadoPedidoLabel = {
  Pendiente: 'Pendiente de pago',
  Confirmado: 'Confirmado ✓',
  Cancelado: 'Cancelado',
  Devuelto: 'Devuelto',
  ADevolver: 'A devolver (pago tardío)'
};

/**
 * Colores por estado (usando variables CSS de theme.css)
 */
export const EstadoPedidoColor = {
  Pendiente: 'var(--color-advertencia)',
  Confirmado: 'var(--color-exito)',
  Cancelado: 'var(--color-texto-muted)',
  Devuelto: 'var(--color-texto-muted)',
  ADevolver: 'var(--color-error)'
};