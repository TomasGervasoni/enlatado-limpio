/**
 * Caja - Entry Point
 * Punto de venta: registradora, ventas, pagos, arqueo
 * 
 * FLUJO:
 * 1. Carga marca.json y aplica variables CSS (apply-brand.js)
 * 2. Verifica autenticación (requireAuth)
 * 3. Si autenticado → monta la app de Caja
 * 4. Si no → muestra login (auth.js)
 */

import { loadAndApplyBrand } from '../shared/apply-brand.js';
import { requireAuth } from '../shared/auth.js';
import { onAuthChange, logout, getUser } from '../shared/api.js';
import { cargarModulosApagados, moduloActivo, mostrarNoDisponible } from '../shared/modulos.js';
import './caja.css'; // Estilos específicos (Vite los inyecta)

// Año en footer
document.getElementById('year').textContent = new Date().getFullYear();

// 1. Aplicar marca al cargar
loadAndApplyBrand().then(({ applied }) => {
  console.log('[Caja] Marca aplicada:', applied, 'variables');
});

// 2. Requerir autenticación y montar app
const appRoot = document.getElementById('app-root');
const headerActions = document.getElementById('headerActions');

requireAuth(appRoot, {
  title: 'Caja',
  brand: { 
    // apply-brand.js ya setea logo vía data-brand-logo, pero podemos pasar nombre
    nombre: 'Caja'
  },
  appInit: (user) => {
    console.log('[Caja] Usuario autenticado:', user);
    mountCajaApp(user);
  }
});

/**
 * Monta la aplicación de Caja tras login exitoso
 */
async function mountCajaApp(user) {
  // Renderizar header con menú de usuario
  headerActions.innerHTML = '';
  renderUserMenu(headerActions, user);
  
  await cargarModulosApagados();
  if (!moduloActivo('Caja') || !moduloActivo('Ventas')) {
    mostrarNoDisponible(appRoot, 'La caja no está disponible en este sistema.');
    return;
  }

  // Contenido principal de Caja (placeholder por ahora)
  appRoot.innerHTML = '';
  appRoot.append(
    createCajaDashboard(user)
  );
}

/**
 * Crea el dashboard placeholder de Caja
 */
function createCajaDashboard(user) {
  const section = document.createElement('section');
  section.className = 'caja-dashboard';
  section.setAttribute('aria-label', 'Panel de Caja');
  
  section.innerHTML = `
    <div class="dashboard-header">
      <h1>Punto de Venta</h1>
      <p class="dashboard-subtitle">Bienvenido, ${escapeHtml(user?.nombreCompleto || user?.email || 'Usuario')}</p>
    </div>
    
    <div class="dashboard-grid">
      <article class="card card-action" data-action="nueva-venta">
        <div class="card-icon" aria-hidden="true">🛒</div>
        <h2>Nueva Venta</h2>
        <p>Registrar una venta en el mostrador</p>
      </article>
      
      <article class="card card-action" data-action="abrir-caja">
        <div class="card-icon" aria-hidden="true">📦</div>
        <h2>Abrir Caja</h2>
        <p>Iniciar arqueo de apertura</p>
      </article>
      
      <article class="card card-action" data-action="cerrar-caja">
        <div class="card-icon" aria-hidden="true">🔒</div>
        <h2>Cerrar Caja</h2>
        <p>Finalizar arqueo de cierre</p>
      </article>
      
      <article class="card card-action" data-action="historial">
        <div class="card-icon" aria-hidden="true">📋</div>
        <h2>Historial</h2>
        <p>Ver ventas del día</p>
      </article>
    </div>
  `;
  
  // Delegación de eventos en las cards
  section.addEventListener('click', (e) => {
    const card = e.target.closest('.card-action');
    if (!card) return;
    
    const action = card.dataset.action;
    handleCajaAction(action);
  });
  
  // Accesibilidad: Enter/Space en cards
  section.addEventListener('keydown', (e) => {
    if ((e.key === 'Enter' || e.key === ' ') && e.target.closest('.card-action')) {
      e.preventDefault();
      e.target.closest('.card-action').click();
    }
  });
  
  return section;
}

/**
 * Maneja acciones del dashboard de Caja
 */
function handleCajaAction(action) {
  const messages = {
    'nueva-venta': '🚧 Nueva Venta - Próximamente',
    'abrir-caja': '🚧 Abrir Caja - Próximamente',
    'cerrar-caja': '🚧 Cerrar Caja - Próximamente',
    'historial': '🚧 Historial - Próximamente'
  };
  
  // Toast simple
  showToast(messages[action] || 'Acción no implementada');
}

/**
 * Renderiza menú de usuario en header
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
      location.reload(); // Recarga para mostrar login
    }
  });
  
  // Cerrar al clickear afuera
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
 * Toast simple (notificación temporal)
 */
function showToast(message) {
  // Remover toast anterior
  const existing = document.querySelector('.toast');
  if (existing) existing.remove();
  
  const toast = document.createElement('div');
  toast.className = 'toast';
  toast.setAttribute('role', 'status');
  toast.setAttribute('aria-live', 'polite');
  toast.textContent = message;
  
  document.body.appendChild(toast);
  
  // Animar entrada
  requestAnimationFrame(() => toast.classList.add('show'));
  
  // Auto-remove
  setTimeout(() => {
    toast.classList.remove('show');
    setTimeout(() => toast.remove(), 200);
  }, 3000);
}

/**
 * Escapa HTML para prevenir XSS (textContent seguro)
 */
function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}