/**
 * inicio.js — Pantalla de inicio de la app Dueño
 * Muestra alertas no leídas y accesos rápidos a las funciones principales
 */

import { api } from '../../shared/api.js';
import { navigate, getNavigationRoutes } from '../router.js';

/**
 * Crea la pantalla de inicio
 * @param {Object|null} user - Usuario autenticado
 * @returns {HTMLElement}
 */
export async function renderInicio(user) {
  const section = document.createElement('section');
  section.className = 'screen-inicio';
  section.setAttribute('aria-label', 'Inicio');

  // Cargar alertas no leídas
  let alertas = [];
  try {
    const response = await api.get('/notificaciones/alertas');
    alertas = response || [];
  } catch (err) {
    console.warn('[Inicio] No se pudieron cargar alertas:', err.message);
  }

  const alertasNoLeidas = alertas.filter(a => !a.leida);
  const tieneAlertas = alertasNoLeidas.length > 0;

  section.innerHTML = `
    <header class="screen-header">
      <h1>Panel de Dueño</h1>
      <p class="screen-subtitle">Bienvenido, ${escapeHtml(user?.nombreCompleto || user?.email || 'Usuario')}</p>
    </header>

    ${tieneAlertas ? `
      <section class="alertas-section" aria-labelledby="alertas-title">
        <h2 id="alertas-title" class="section-title">
          <span class="section-icon" aria-hidden="true">🔔</span>
          Alertas no leídas (${alertasNoLeidas.length})
        </h2>
        <div class="alertas-list" role="list">
          ${alertasNoLeidas.slice(0, 5).map(alerta => `
            <article class="alerta-item" role="listitem" data-alerta-id="${alerta.id}">
              <div class="alerta-content">
                <span class="alerta-tipo" aria-hidden="true">${getAlertaIcon(alerta.tipo)}</span>
                <div class="alerta-texto">
                  <strong>${escapeHtml(alerta.tipo)}</strong>
                  <p>${escapeHtml(alerta.mensaje)}</p>
                </div>
                <time class="alerta-fecha" datetime="${alerta.fechaUtc}">${formatRelativeTime(alerta.fechaUtc)}</time>
              </div>
              <button class="btn btn-ghost btn-sm alerta-leer" data-alerta-id="${alerta.id}" aria-label="Marcar como leída">
                ✓ Leída
              </button>
            </article>
          `).join('')}
        </div>
        ${alertasNoLeidas.length > 5 ? `
          <button class="btn btn-secondary btn-block" id="verTodasAlertas">
            Ver todas las alertas (${alertasNoLeidas.length})
          </button>
        ` : ''}
      </section>
    ` : ''}

    <section class="accesos-section" aria-labelledby="accesos-title">
      <h2 id="accesos-title" class="section-title">
        <span class="section-icon" aria-hidden="true">⚡</span>
        Accesos rápidos
      </h2>
      <nav class="accesos-grid" role="list">
        ${getNavigationRoutes().filter(r => r.path !== '#/inicio').map(route => `
          <a href="${route.path}" class="acceso-card" role="listitem" data-route="${route.path}">
            <span class="acceso-icon" aria-hidden="true">${route.icon}</span>
            <span class="acceso-label">${route.label}</span>
            <span class="acceso-chevron" aria-hidden="true">›</span>
          </a>
        `).join('')}
      </nav>
    </section>

    <section class="resumen-section" aria-labelledby="resumen-title">
      <h2 id="resumen-title" class="section-title">
        <span class="section-icon" aria-hidden="true">📊</span>
        Resumen rápido
      </h2>
      <div class="resumen-grid" id="resumenGrid" role="list">
        <article class="resumen-card skeleton" role="listitem">
          <span class="resumen-label">Productos con stock bajo</span>
          <span class="resumen-valor">—</span>
        </article>
        <article class="resumen-card skeleton" role="listitem">
          <span class="resumen-label">Ventas hoy</span>
          <span class="resumen-valor">—</span>
        </article>
        <article class="resumen-card skeleton" role="listitem">
          <span class="resumen-label">Caja abierta</span>
          <span class="resumen-valor">—</span>
        </article>
        <article class="resumen-card skeleton" role="listitem">
          <span class="resumen-label">Alertas activas</span>
          <span class="resumen-valor">${tieneAlertas ? alertasNoLeidas.length : 0}</span>
        </article>
      </div>
    </section>
  `;

  // Event listeners
  setupEventListeners(section, alertasNoLeidas);

  // Cargar resumen en background
  loadResumen(section);

  return section;
}

function setupEventListeners(section, alertasNoLeidas) {
  // Navegación por tarjetas de acceso
  section.querySelectorAll('.acceso-card').forEach(card => {
    card.addEventListener('click', (e) => {
      e.preventDefault();
      navigate(card.dataset.route);
    });

    // Soporte teclado
    card.addEventListener('keydown', (e) => {
      if (e.key === 'Enter' || e.key === ' ') {
        e.preventDefault();
        navigate(card.dataset.route);
      }
    });
  });

  // Marcar alertas como leídas
  section.querySelectorAll('.alerta-leer').forEach(btn => {
    btn.addEventListener('click', async (e) => {
      e.stopPropagation();
      const alertaId = btn.dataset.alertaId;
      try {
        await api.post(`/notificaciones/alertas/${alertaId}/leer`);
        // Recargar pantalla
        window.location.reload();
      } catch (err) {
        showToast('Error al marcar como leída: ' + err.message, 'error');
      }
    });
  });

  // Ver todas las alertas
  const verTodasBtn = section.querySelector('#verTodasAlertas');
  if (verTodasBtn) {
    verTodasBtn.addEventListener('click', () => {
      navigate('#/avisos');
    });
  }
}

async function loadResumen(section) {
  try {
    const [stockBajo, ventasHoy, cajaAbierta] = await Promise.allSettled([
      api.get('/reportes/stock-bajo'),
      api.get('/reportes/ventas-diarias?desde=' + formatDateParam(new Date()) + '&hasta=' + formatDateParam(new Date())),
      api.get('/caja/arqueo-abierto') // Asumiendo endpoint que devuelve arqueo abierto
    ]);

    const grid = section.querySelector('#resumenGrid');
    if (!grid) return;

    const cards = grid.querySelectorAll('.resumen-card');
    cards.forEach(c => c.classList.remove('skeleton'));

    if (stockBajo.status === 'fulfilled') {
      cards[0].querySelector('.resumen-valor').textContent = stockBajo.value?.length || 0;
    } else {
      cards[0].querySelector('.resumen-valor').textContent = 'Error';
    }

    if (ventasHoy.status === 'fulfilled') {
      const total = ventasHoy.value?.reduce((sum, v) => sum + (v.totalVentas || 0), 0) || 0;
      cards[1].querySelector('.resumen-valor').textContent = formatCurrency(total);
    } else {
      cards[1].querySelector('.resumen-valor').textContent = 'Error';
    }

    if (cajaAbierta.status === 'fulfilled' && cajaAbierta.value) {
      cards[2].querySelector('.resumen-valor').textContent = 'Sí';
      cards[2].classList.add('activo');
    } else {
      cards[2].querySelector('.resumen-valor').textContent = 'No';
    }

    cards[3].querySelector('.resumen-valor').textContent = alertasNoLeidas.length;

  } catch (err) {
    console.warn('[Inicio] Error cargando resumen:', err);
    section.querySelectorAll('.resumen-card').forEach(c => {
      c.classList.remove('skeleton');
      c.querySelector('.resumen-valor').textContent = 'Error';
    });
  }
}

// Utilidades
function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}

function getAlertaIcon(tipo) {
  const icons = {
    'StockNegativo': '🔴',
    'StockBajoMinimo': '🟡',
    'DiscrepanciaStock': '🟠',
    'PagoTardioSinStock': '🔵',
    'VentaConfirmada': '🟢'
  };
  return icons[tipo] || '⚠️';
}

function formatRelativeTime(isoString) {
  const fecha = new Date(isoString);
  const ahora = new Date();
  const diffMs = ahora - fecha;
  const diffMin = Math.floor(diffMs / 60000);
  const diffHoras = Math.floor(diffMs / 3600000);
  const diffDias = Math.floor(diffMs / 86400000);

  if (diffMin < 1) return 'Ahora mismo';
  if (diffMin < 60) return `Hace ${diffMin} min`;
  if (diffHoras < 24) return `Hace ${diffHoras} h`;
  if (diffDias < 7) return `Hace ${diffDias} d`;
  return fecha.toLocaleDateString('es-AR');
}

function formatDateParam(date) {
  return date.toISOString().split('T')[0];
}

function formatCurrency(amount) {
  return new Intl.NumberFormat('es-AR', {
    style: 'currency',
    currency: 'ARS',
    minimumFractionDigits: 0,
    maximumFractionDigits: 0
  }).format(amount);
}

export default { renderInicio };