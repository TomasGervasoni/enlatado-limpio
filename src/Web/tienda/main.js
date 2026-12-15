/**
 * Tienda - Entry Point
 * Catálogo público y carrito de compras (e-commerce)
 */

import { loadAndApplyBrand } from '../shared/apply-brand.js';
import { onAuthChange } from '../shared/api.js';
import './tienda.css';
import { initRouter, navigate, onRouteChange, getCurrentRoute } from './router.js';
import { createCatalogoPage } from './pages/catalogo.js';
import { createProductoPage } from './pages/producto.js';
import { createCarritoPage } from './pages/carrito.js';
import { createCheckoutPage } from './pages/checkout.js';
import { createResultadoPage } from './pages/resultado.js';
import { cart } from './cart.js';
import { cargarModulosApagados, moduloActivo, mostrarNoDisponible } from '../shared/modulos.js';

// Año en footer
document.getElementById('year').textContent = new Date().getFullYear();

// Aplicar marca
loadAndApplyBrand().then(({ applied }) => {
  console.log('[Tienda] Marca aplicada:', applied, 'variables');
});

// Inicializar router
initRouter();

// Si el módulo de pedidos está apagado, la tienda muestra un aviso y nada más
const modulosListos = cargarModulosApagados();

const appRoot = document.getElementById('app-root');
const headerActions = document.getElementById('headerActions');

// Tienda es pública: no requerimos auth para entrar
// Pero mostramos estado de usuario si está logueado
onAuthChange((state) => {
  headerActions.innerHTML = '';
  if (state.user) {
    renderUserMenu(headerActions, state.user);
  } else {
    renderLoginLink(headerActions);
  }
});

// Escuchar cambios de ruta y renderizar página correspondiente
// El router entrega { route, params, query }; la ruta es la config de la página.
onRouteChange(({ route: config, params }) => {
  modulosListos.then(() => {
    if (!moduloActivo('Pedidos')) {
      mostrarNoDisponible(appRoot, 'La tienda online no está disponible en este sistema.');
      return;
    }
    renderPage(config.component, params, config.estado);
  });
});

/**
 * Renderiza la página según el componente
 */
function renderPage(component, params, estadoExtra) {
  // Limpiar página anterior
  if (appRoot._cleanup) {
    appRoot._cleanup();
    appRoot._cleanup = null;
  }
  appRoot.innerHTML = '';
  
  let pageElement;
  
  switch (component) {
    case 'catalogo':
      pageElement = createCatalogoPage();
      break;
    case 'producto':
      pageElement = createProductoPage();
      break;
    case 'carrito':
      pageElement = createCarritoPage();
      break;
    case 'checkout':
      // Verificar que hay items en el carrito
      if (cart.getItems().length === 0) {
        navigate('/carrito');
        toast.warning('Tu carrito está vacío');
        return;
      }
      pageElement = createCheckoutPage();
      break;
    case 'resultado':
      pageElement = createResultadoPage(estadoExtra);
      break;
    default:
      pageElement = createCatalogoPage();
  }
  
  appRoot.appendChild(pageElement);
  // Scroll al top
  window.scrollTo(0, 0);
}

/**
 * Menú de usuario logueado
 */
function renderUserMenu(container, user) {
  const wrapper = document.createElement('div');
  wrapper.className = 'user-menu';
  
  const trigger = document.createElement('button');
  trigger.className = 'user-menu-trigger btn btn-ghost';
  trigger.setAttribute('aria-expanded', 'false');
  trigger.setAttribute('aria-haspopup', 'true');
  trigger.innerHTML = `
    <span class="user-avatar" aria-hidden="true">${escapeHtml(user?.nombreCompleto?.[0]?.toUpperCase() || 'U')}</span>
    <span class="user-name">${escapeHtml(user?.nombreCompleto || user?.email || 'Mi cuenta')}</span>
    <span class="user-chevron" aria-hidden="true">▼</span>
  `;
  
  const dropdown = document.createElement('div');
  dropdown.className = 'user-menu-dropdown';
  dropdown.hidden = true;
  dropdown.setAttribute('role', 'menu');
  dropdown.innerHTML = `
    <div class="user-menu-header">
      <strong>${escapeHtml(user?.nombreCompleto || 'Usuario')}</strong>
      <small>${escapeHtml(user?.email || '')}</small>
    </div>
    <hr class="user-menu-divider">
    <a href="/dueno/" class="user-menu-item" role="menuitem">Panel de administración</a>
    <button class="user-menu-item" role="menuitem" data-action="logout">Cerrar sesión</button>
  `;
  
  let open = false;
  const toggle = () => {
    open = !open;
    trigger.setAttribute('aria-expanded', open);
    dropdown.hidden = !open;
  };
  
  trigger.addEventListener('click', toggle);
  dropdown.addEventListener('click', async (e) => {
    if (e.target.dataset.action === 'logout') {
      e.preventDefault();
      const { logout } = await import('../shared/api.js');
      await logout();
      location.reload();
    }
  });
  
  document.addEventListener('click', (e) => {
    if (open && !wrapper.contains(e.target)) {
      open = false;
      trigger.setAttribute('aria-expanded', 'false');
      dropdown.hidden = true;
    }
  });
  
  wrapper.append(trigger, dropdown);
  container.appendChild(wrapper);
}

/**
 * Link de login (va al panel de dueño)
 */
function renderLoginLink(container) {
  const link = document.createElement('a');
  link.href = '/dueno/';
  link.className = 'btn btn-primary';
  link.textContent = 'Ingresar';
  container.appendChild(link);
}

/**
 * Toast global (reutiliza el de shared si existe, sino usa el local)
 */
import { toast } from './toast.js';

// Exponer toast globalmente para compatibilidad
window.toast = toast;

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}