/**
 * router.js — Router hash-based simple para la tienda SPA
 * Navegación client-side sin recargar la página.
 * 
 * Rutas:
 * - #/                    → Catálogo
 * - #/producto/:id        → Detalle de producto
 * - #/carrito             → Carrito
 * - #/checkout            → Checkout (datos comprador)
 * - #/aprobado?pedidoId=X → Pago aprobado
 * - #/pendiente?pedidoId=X → Pago pendiente
 * - #/rechazado?pedidoId=X → Pago rechazado
 */

export const routes = {
  '/': { component: 'catalogo', title: 'Catálogo' },
  '/producto/:id': { component: 'producto', title: 'Producto' },
  '/carrito': { component: 'carrito', title: 'Carrito' },
  '/checkout': { component: 'checkout', title: 'Finalizar compra' },
  '/aprobado': { component: 'resultado', title: 'Pago aprobado', estado: 'aprobado' },
  '/pendiente': { component: 'resultado', title: 'Pago pendiente', estado: 'pendiente' },
  '/rechazado': { component: 'resultado', title: 'Pago rechazado', estado: 'rechazado' }
};

// Estado actual de la ruta
let currentRoute = null;
let currentParams = {};
let currentQuery = {};
let routeChangeListeners = new Set();

/**
 * Parsea el hash actual y extrae ruta, parámetros y query string
 */
function parseHash() {
  const hash = location.hash.slice(1) || '/';
  const [pathPart, queryPart] = hash.split('?');
  
  // Parsear query string
  const query = {};
  if (queryPart) {
    new URLSearchParams(queryPart).forEach((value, key) => {
      query[key] = value;
    });
  }
  
  // Buscar ruta que coincida
  for (const [pattern, config] of Object.entries(routes)) {
    const regexPattern = pattern
      .replace(/:(\w+)/g, '(?<$1>[^/]+)')
      .replace(/\//g, '\\/');
    const regex = new RegExp(`^${regexPattern}$`);
    const match = pathPart.match(regex);
    
    if (match) {
      const params = match.groups || {};
      return { config, params, query, path: pathPart };
    }
  }
  
  // No coincide → redirigir a home
  return { config: routes['/'], params: {}, query, path: '/' };
}

/**
 * Navega a una nueva ruta (actualiza hash)
 * @param {string} path - Ruta con parámetros (ej: '/producto/123')
 * @param {Object} [query] - Query string opcional
 */
export function navigate(path, query = {}) {
  const search = new URLSearchParams(query).toString();
  const hash = search ? `#${path}?${search}` : `#${path}`;
  location.hash = hash;
}

/**
 * Suscribe a cambios de ruta
 * @param {Function} listener - Recibe { route, params, query }
 * @returns {Function} cleanup
 */
export function onRouteChange(listener) {
  routeChangeListeners.add(listener);
  // Notificar ruta actual inmediatamente
  if (currentRoute) {
    listener({ route: currentRoute, params: currentParams, query: currentQuery });
  }
  return () => routeChangeListeners.delete(listener);
}

function notifyListeners() {
  for (const listener of routeChangeListeners) {
    listener({ route: currentRoute, params: currentParams, query: currentQuery });
  }
}

/**
 * Inicializa el router (escucha hashchange)
 */
export function initRouter() {
  window.addEventListener('hashchange', () => {
    const { config, params, query } = parseHash();
    currentRoute = config;
    currentParams = params;
    currentQuery = query;
    notifyListeners();
  });
  
  // Carga inicial
  const { config, params, query } = parseHash();
  currentRoute = config;
  currentParams = params;
  currentQuery = query;
  notifyListeners();
}

/**
 * Obtiene la ruta actual
 * @returns {{config, params, query}}
 */
export function getCurrentRoute() {
  return { config: currentRoute, params: currentParams, query: currentQuery };
}

/**
 * Genera URL para una ruta con parámetros
 * @param {string} pattern - Patrón de ruta (ej: '/producto/:id')
 * @param {Object} params - Parámetros para reemplazar
 * @param {Object} [query] - Query string
 * @returns {string} Hash completo
 */
export function urlFor(pattern, params = {}, query = {}) {
  let path = pattern;
  for (const [key, value] of Object.entries(params)) {
    path = path.replace(`:${key}`, encodeURIComponent(value));
  }
  const search = new URLSearchParams(query).toString();
  return search ? `#${path}?${search}` : `#${path}`;
}