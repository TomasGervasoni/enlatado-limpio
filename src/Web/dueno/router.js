/**
 * router.js — SPA hash routing para la app Dueño
 * Maneja navegación entre pantallas, historial y guards de autenticación
 */

import { api } from '../shared/api.js';

/**
 * Muestra un toast notification
 * @param {string} message - Mensaje a mostrar
 * @param {string} type - Tipo: 'info', 'success', 'warning', 'error'
 */
export function showToast(message, type = 'info') {
  const existing = document.querySelector('.toast');
  if (existing) existing.remove();

  const toast = document.createElement('div');
  toast.className = `toast toast-${type}`;
  toast.setAttribute('role', 'status');
  toast.setAttribute('aria-live', 'polite');
  toast.textContent = message;

  document.body.appendChild(toast);
  requestAnimationFrame(() => toast.classList.add('show'));
  setTimeout(() => {
    toast.classList.remove('show');
    setTimeout(() => toast.remove(), 200);
  }, 3000);
}

/** @type {Map<string, { render: Function, requiresAuth: boolean, cleanup?: Function }>} */
import { rutaPermitida, ocultarAccesosApagados, moduloActivo } from '../shared/modulos.js';

const routes = new Map();

/** @type {HTMLElement|null} */
let appRoot = null;

/** @type {Function|null} */
let onRouteChange = null;

/**
 * Registra una ruta
 * @param {string} path - Hash path (ej: '#/escanear')
 * @param {Object} config
 *   - render: Function(user) -> HTMLElement
 *   - requiresAuth: boolean
 *   - cleanup?: Function() - Limpieza al salir de la pantalla
 */
export function registerRoute(path, config) {
  routes.set(path, config);
}

/**
 * Inicializa el router
 * @param {HTMLElement} root - Elemento contenedor
 * @param {Function} routeChangeCallback - Callback al cambiar ruta
 */
export function initRouter(root, routeChangeCallback) {
  appRoot = root;
  onRouteChange = routeChangeCallback;

  window.addEventListener('hashchange', handleHashChange);
  // Manejar carga inicial
  handleHashChange();
}

/**
 * Navega a una ruta
 * @param {string} path - Hash path
 */
export function navigate(path) {
  window.location.hash = path;
}

/**
 * Obtiene la ruta actual
 * @returns {string}
 */
export function getCurrentRoute() {
  return window.location.hash || '#/inicio';
}

/**
 * Handler de cambio de hash
 */
async function handleHashChange() {
  const hash = window.location.hash || '#/inicio';
  const routeConfig = routes.get(hash);

  if (!routeConfig || !rutaPermitida(hash)) {
    // Ruta inexistente o de un módulo apagado → volver al inicio
    window.location.hash = '#/inicio';
    return;
  }

  // Verificar autenticación si la ruta la requiere
  if (routeConfig.requiresAuth) {
    const { isAuthenticated, getUser } = await import('../shared/api.js');
    if (!isAuthenticated()) {
      // No autenticado → el requireAuth del main.js manejará el login
      return;
    }
  }

  // Ejecutar cleanup de ruta anterior si existe
  if (appRoot._currentCleanup) {
    appRoot._currentCleanup();
    appRoot._currentCleanup = null;
  }

  // Renderizar nueva ruta
  const user = (await import('../shared/api.js')).getUser();
  try {
    const element = await routeConfig.render(user);
    appRoot.innerHTML = '';
    appRoot.appendChild(element);
    ocultarAccesosApagados(appRoot);
    appRoot._currentCleanup = routeConfig.cleanup || null;

    if (onRouteChange) {
      onRouteChange(hash, user);
    }
  } catch (err) {
    console.error(`[Router] Error renderizando ${hash}:`, err);
    appRoot.innerHTML = `<div class="error-screen" role="alert">
      <h2>Error al cargar la pantalla</h2>
      <p>${err.message}</p>
      <button class="btn btn-primary" onclick="window.location.hash='#/inicio'">Volver al inicio</button>
    </div>`;
  }
}

/**
 * Obtiene las rutas registradas (para navegación)
 * @returns {Array<{path: string, label: string, icon: string}>}
 */
export function getNavigationRoutes() {
  const navRoutes = [
    { path: '#/inicio', label: 'Inicio', icon: '🏠' },
    { path: '#/escanear', label: 'Escanear', icon: '📷', modulo: 'Scan' },
    { path: '#/ingreso', label: 'Ingreso mercadería', icon: '📦', modulo: 'Compras' },
    { path: '#/importar', label: 'Importar CSV/Excel', icon: '📊', modulo: 'Productos' },
    { path: '#/conteo', label: 'Conteo físico', icon: '📋', modulo: 'Productos' },
    { path: '#/productos', label: 'Productos', icon: '🏷️', modulo: 'Productos' },
    { path: '#/reportes', label: 'Reportes', icon: '📈', modulo: 'Reportes' },
    { path: '#/avisos', label: 'Avisos', icon: '🔔', modulo: 'Notificaciones' },
  ];
  // Módulos apagados (Modulos:Desactivados): su pantalla no se muestra en el menú.
  return navRoutes.filter(r => routes.has(r.path) && moduloActivo(r.modulo));
}

export default {
  registerRoute,
  initRouter,
  navigate,
  getCurrentRoute,
  getNavigationRoutes,
  showToast
};