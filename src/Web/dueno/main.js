/**
 * Dueño - Entry Point
 * Panel de administración: reportes, stock, usuarios, configuración
 * SPA con hash routing para navegación móvil
 */

import { loadAndApplyBrand } from '../shared/apply-brand.js';
import { requireAuth } from '../shared/auth.js';
import { onAuthChange, logout, getUser } from '../shared/api.js';
import { initRouter, navigate, registerRoute, getNavigationRoutes } from './router.js';
import './dueno.css';

// Importar pantallas
import { renderInicio } from './screens/inicio.js';
import { renderEscanear } from './screens/escanear.js';
import { renderIngresoMercaderia } from './screens/ingreso-mercaderia.js';
import { renderImportar } from './screens/importar.js';
import { renderConteoFisico } from './screens/conteo-fisico.js';
import { renderProductos } from './screens/productos.js';
import { renderReportes } from './screens/reportes.js';
import { renderAvisos } from './screens/avisos.js';

// Año en footer
document.getElementById('year').textContent = new Date().getFullYear();

// Aplicar marca
loadAndApplyBrand().then(({ applied }) => {
  console.log('[Dueño] Marca aplicada:', applied, 'variables');
});

const appRoot = document.getElementById('app-root');
const headerActions = document.getElementById('headerActions');

// Registrar rutas
registerRoute('#/inicio', {
  render: renderInicio,
  requiresAuth: true
});

registerRoute('#/escanear', {
  render: renderEscanear,
  requiresAuth: true,
  cleanup: () => {
    // El cleanup se maneja en la pantalla
  }
});

registerRoute('#/ingreso', {
  render: renderIngresoMercaderia,
  requiresAuth: true
});

registerRoute('#/importar', {
  render: renderImportar,
  requiresAuth: true
});

registerRoute('#/conteo', {
  render: renderConteoFisico,
  requiresAuth: true
});

registerRoute('#/productos', {
  render: renderProductos,
  requiresAuth: true
});

registerRoute('#/reportes', {
  render: renderReportes,
  requiresAuth: true
});

registerRoute('#/avisos', {
  render: renderAvisos,
  requiresAuth: true
});

// Inicializar router
initRouter(appRoot, (hash, user) => {
  updateActiveNav(hash);
});

requireAuth(appRoot, {
  title: 'Dueño',
  brand: { nombre: 'Dueño' },
  appInit: (user) => {
    console.log('[Dueño] Usuario autenticado:', user);
    mountDuenoApp(user);
  }
});

async function cargarModulosApagados() {
  try {
    const r = await fetch('/api/v1/modulos', { signal: AbortSignal.timeout(3000) });
    globalThis.__modulosOff = r.ok ? (await r.json()).desactivados || [] : [];
  } catch {
    globalThis.__modulosOff = [];
  }
}

async function mountDuenoApp(user) {
  await cargarModulosApagados();
  headerActions.innerHTML = '';
  renderUserMenu(headerActions, user);

  // La navegación se maneja via router y hashchange
  // Renderizar navegación inferior móvil
  renderBottomNav();

  // Navegar a inicio si no hay hash
  if (!window.location.hash) {
    navigate('#/inicio');
  }
}

function renderBottomNav() {
  // Crear navegación inferior fija para móvil
  const existingNav = document.querySelector('.bottom-nav');
  if (existingNav) existingNav.remove();

  const nav = document.createElement('nav');
  nav.className = 'bottom-nav';
  nav.setAttribute('role', 'navigation');
  nav.setAttribute('aria-label', 'Navegación principal');

  const routes = getNavigationRoutes();
  nav.innerHTML = routes.map(route => `
    <a href="${route.path}" class="bottom-nav-item" data-route="${route.path}" role="button" aria-label="${route.label}">
      <span class="bottom-nav-icon" aria-hidden="true">${route.icon}</span>
      <span class="bottom-nav-label">${route.label}</span>
    </a>
  `).join('');

  document.body.appendChild(nav);

  // Event listeners para navegación
  nav.querySelectorAll('.bottom-nav-item').forEach(item => {
    item.addEventListener('click', (e) => {
      e.preventDefault();
      navigate(item.dataset.route);
    });
  });

  // Actualizar estado activo inicial
  updateActiveNav(window.location.hash || '#/inicio');
}

function updateActiveNav(hash) {
  document.querySelectorAll('.bottom-nav-item, .acceso-card').forEach(el => {
    const isActive = el.dataset.route === hash || el.getAttribute('href') === hash;
    el.classList.toggle('active', isActive);
    if (isActive) {
      el.setAttribute('aria-current', 'page');
    } else {
      el.removeAttribute('aria-current');
    }
  });
}

function renderUserMenu(container, user) {
  const wrapper = document.createElement('div');
  wrapper.className = 'user-menu';

  const trigger = document.createElement('button');
  trigger.className = 'user-menu-trigger btn btn-ghost';
  trigger.setAttribute('aria-expanded', 'false');
  trigger.setAttribute('aria-haspopup', 'true');
  trigger.innerHTML = `
    <span class="user-avatar" aria-hidden="true">${escapeHtml(user?.nombreCompleto?.[0]?.toUpperCase() || 'U')}</span>
    <span class="user-name">${escapeHtml(user?.nombreCompleto || user?.email || 'Usuario')}</span>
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

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}