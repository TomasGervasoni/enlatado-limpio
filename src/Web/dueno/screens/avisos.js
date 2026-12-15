/**
 * avisos.js — Pantalla de avisos (suscripción push)
 * Botón "Activar avisos" → pide permiso de notificaciones, suscribe con clave VAPID pública
 * Service worker muestra notificación y al tocarla abre la pantalla correspondiente
 * Lista de alertas con marcar como leída
 */

import { api } from '../../shared/api.js';
import { showToast } from '../router.js';

let pushSubscription = null;
let vapidPublicKey = null;
let alertas = [];
let swRegistration = null;

/**
 * Convierte clave VAPID base64url a Uint8Array
 * @param {string} base64url
 * @returns {Uint8Array}
 */
function urlBase64ToUint8Array(base64url) {
  const padding = '='.repeat((4 - (base64url.length % 4)) % 4);
  const base64 = (base64url + padding).replace(/-/g, '+').replace(/_/g, '/');
  const rawData = atob(base64);
  const outputArray = new Uint8Array(rawData.length);
  for (let i = 0; i < rawData.length; ++i) {
    outputArray[i] = rawData.charCodeAt(i);
  }
  return outputArray;
}

/**
 * Crea la pantalla de avisos
 * @param {Object|null} user - Usuario autenticado
 * @returns {HTMLElement}
 */
export async function renderAvisos(user) {
  const section = document.createElement('section');
  section.className = 'screen-avisos';
  section.setAttribute('aria-label', 'Avisos y notificaciones');

  // Cargar clave VAPID pública
  await cargarVapidKey();

  // Verificar estado de suscripción
  await verificarSuscripcion();

  // Cargar alertas
  await cargarAlertas();

  section.innerHTML = renderAvisosHTML();

  setupEventListeners(section);

  return section;
}

function renderAvisosHTML() {
  const notificacionesSoportadas = 'Notification' in window && 'serviceWorker' in navigator && 'PushManager' in window;
  const permisoActual = notificacionesSoportadas ? Notification.permission : 'unsupported';
  const suscrito = pushSubscription !== null;

  return `
    <header class="screen-header">
      <h1>Avisos y notificaciones</h1>
      <p class="screen-subtitle">Recibí alertas de stock, ventas y novedades en tu celular</p>
    </header>

    <section class="push-section" aria-labelledby="push-title">
      <h2 id="push-title" class="section-title">
        <span class="section-icon" aria-hidden="true">🔔</span>
        Notificaciones push
      </h2>

      <div class="push-status-card ${suscrito ? 'suscrito' : ''} ${permisoActual === 'denied' ? 'denegado' : ''}">
        <div class="push-status-icon" aria-hidden="true">
          ${suscrito ? '✅' : permisoActual === 'denied' ? '🚫' : permisoActual === 'granted' ? '⚠️' : '🔔'}
        </div>
        <div class="push-status-info">
          <strong>${getPushStatusText(suscrito, permisoActual)}</strong>
          <p>${getPushStatusDescription(suscrito, permisoActual, notificacionesSoportadas)}</p>
        </div>
        <div class="push-status-actions">
          ${renderPushActions(suscrito, permisoActual, notificacionesSoportadas)}
        </div>
      </div>

      ${notificacionesSoportadas && !suscrito && permisoActual !== 'denied' ? `
        <details class="push-explicacion">
          <summary>¿Cómo funcionan las notificaciones?</summary>
          <div class="explicacion-content">
            <h4>Qué recibís</h4>
            <ul>
              <li>🔴 <strong>Stock negativo</strong>: cuando el stock queda por debajo de 0</li>
              <li>🟡 <strong>Stock bajo mínimo</strong>: cuando llega al mínimo configurado</li>
              <li>🟠 <strong>Discrepancia de stock</strong>: diferencia entre sistema y conteo físico</li>
              <li>🟢 <strong>Venta confirmada</strong>: resumen de ventas del día</li>
              <li>🔵 <strong>Pago tardío sin stock</strong>: pedido online que llegó tarde sin stock</li>
            </ul>
            <h4>Privacidad</h4>
            <p>Las notificaciones se envían directamente desde nuestro servidor usando Web Push (VAPID). No usamos servicios de terceros como Firebase. Tu suscripción está vinculada a tu usuario y sucursal.</p>
            <h4>Permisos</h4>
            <p>El navegador te pedirá permiso para mostrar notificaciones. Podés revocarlo en cualquier momento desde la configuración del sitio.</p>
          </div>
        </details>
      ` : ''}
    </section>

    <section class="alertas-section" aria-labelledby="alertas-title">
      <div class="section-header-row">
        <h2 id="alertas-title" class="section-title">
          <span class="section-icon" aria-hidden="true">📋</span>
          Alertas (${alertas.filter(a => !a.leida).length} no leídas)
        </h2>
        <button class="btn btn-ghost btn-sm" id="marcarTodasLeidasBtn" ${alertas.some(a => !a.leida) ? '' : 'disabled'}>
          Marcar todas como leídas
        </button>
      </div>

      ${alertas.length === 0 ? `
        <div class="empty-state">
          <span class="empty-icon" aria-hidden="true">📭</span>
          <p>No hay alertas</p>
          <small>Las alertas aparecen cuando hay eventos de stock o ventas</small>
        </div>
      ` : `
        <div class="alertas-list" role="list">
          ${alertas.map(alerta => `
            <article class="alerta-item ${alerta.leida ? 'leida' : ''}" role="listitem" data-alerta-id="${alerta.id}">
              <div class="alerta-content">
                <span class="alerta-tipo" aria-hidden="true">${getAlertaIcon(alerta.tipo)}</span>
                <div class="alerta-texto">
                  <strong>${escapeHtml(alerta.tipo)}</strong>
                  <p>${escapeHtml(alerta.mensaje)}</p>
                </div>
                <time class="alerta-fecha" datetime="${alerta.fechaUtc}">${formatRelativeTime(alerta.fechaUtc)}</time>
              </div>
              ${!alerta.leida ? `
                <button class="btn btn-ghost btn-sm alerta-leer" data-alerta-id="${alerta.id}" aria-label="Marcar como leída">
                  ✓ Leída
                </button>
              ` : ''}
            </article>
          `).join('')}
        </div>
      `}
    </section>
  `;
}

function getPushStatusText(suscrito, permiso) {
  if (suscrito) return 'Notificaciones activadas';
  if (permiso === 'denied') return 'Notificaciones bloqueadas';
  if (permiso === 'granted') return 'Permiso concedido, no suscrito';
  return 'Notificaciones desactivadas';
}

function getPushStatusDescription(suscrito, permiso, soportadas) {
  if (!soportadas) return 'Tu navegador no soporta notificaciones push.';
  if (suscrito) return 'Recibirás alertas en segundo plano aunque la app esté cerrada.';
  if (permiso === 'denied') return 'Habilitá notificaciones en la configuración del navegador para este sitio.';
  if (permiso === 'granted') return 'Tocá "Activar avisos" para suscribirte.';
  return 'Tocá "Activar avisos" para permitir notificaciones y suscribirte.';
}

function renderPushActions(suscrito, permiso, soportadas) {
  if (!soportadas) {
    return '<span class="push-unsupported">Navegador no compatible</span>';
  }
  if (suscrito) {
    return `
      <button class="btn btn-secondary btn-sm" id="desuscribirBtn">Desactivar avisos</button>
      <button class="btn btn-ghost btn-sm" id="probarNotificacionBtn">Probar notificación</button>
    `;
  }
  if (permiso === 'denied') {
    return `
      <a href="#" class="btn btn-secondary btn-sm" id="abrirConfigBtn" target="_blank" rel="noopener">
        Abrir configuración
      </a>
    `;
  }
  return `
    <button class="btn btn-primary btn-lg" id="activarAvisosBtn">
      <span class="btn-icon" aria-hidden="true">🔔</span>
      <span class="btn-text">Activar avisos</span>
    </button>
  `;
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

async function cargarVapidKey() {
  try {
    const response = await api.get('/notificaciones/vapid-public-key');
    vapidPublicKey = response?.publicKey;
  } catch (err) {
    console.warn('[Avisos] No se pudo cargar clave VAPID:', err);
  }
}

async function verificarSuscripcion() {
  if (!('serviceWorker' in navigator) || !('PushManager' in window)) return;

  try {
    swRegistration = await navigator.serviceWorker.ready;
    const subscription = await swRegistration.pushManager.getSubscription();
    pushSubscription = subscription;
  } catch (err) {
    console.warn('[Avisos] Error verificando suscripción:', err);
  }
}

async function cargarAlertas() {
  try {
    const response = await api.get('/notificaciones/alertas');
    alertas = response || [];
  } catch (err) {
    console.warn('[Avisos] Error cargando alertas:', err);
    alertas = [];
  }
}

function setupEventListeners(section) {
  // Activar avisos
  section.querySelector('#activarAvisosBtn')?.addEventListener('click', activarAvisos);

  // Desuscribir
  section.querySelector('#desuscribirBtn')?.addEventListener('click', desuscribir);

  // Probar notificación
  section.querySelector('#probarNotificacionBtn')?.addEventListener('click', probarNotificacion);

  // Abrir configuración (para permisos denegados)
  const abrirConfigBtn = section.querySelector('#abrirConfigBtn');
  if (abrirConfigBtn) {
    abrirConfigBtn.href = getNotificationSettingsUrl();
  }

  // Marcar alertas como leídas
  section.querySelectorAll('.alerta-leer').forEach(btn => {
    btn.addEventListener('click', async (e) => {
      const alertaId = btn.dataset.alertaId;
      await marcarAlertaLeida(alertaId);
    });
  });

  // Marcar todas como leídas
  section.querySelector('#marcarTodasLeidasBtn')?.addEventListener('click', async () => {
    const noLeidas = alertas.filter(a => !a.leida);
    for (const alerta of noLeidas) {
      await marcarAlertaLeida(alerta.id, false);
    }
    showToast('Todas las alertas marcadas como leídas', 'success');
    location.reload();
  });
}

async function activarAvisos() {
  const btn = document.querySelector('#activarAvisosBtn');
  if (!btn) return;

  btn.disabled = true;
  btn.innerHTML = '<span class="spinner" aria-hidden="true"></span> Solicitando permiso...';

  try {
    // 1. Pedir permiso de notificaciones
    const permission = await Notification.requestPermission();
    if (permission !== 'granted') {
      throw new Error('Permiso denegado por el usuario');
    }

    btn.innerHTML = '<span class="spinner" aria-hidden="true"></span> Suscribiendo...';

    // 2. Verificar service worker
    if (!swRegistration) {
      swRegistration = await navigator.serviceWorker.ready;
    }

    // 3. Suscribir con clave VAPID
    if (!vapidPublicKey) {
      await cargarVapidKey();
    }

    if (!vapidPublicKey) {
      throw new Error('Clave VAPID no disponible');
    }

    const applicationServerKey = urlBase64ToUint8Array(vapidPublicKey);

    pushSubscription = await swRegistration.pushManager.subscribe({
      userVisibleOnly: true,
      applicationServerKey
    });

    // 4. Enviar suscripción al backend
    await api.post('/notificaciones/suscribir', {
      endpoint: pushSubscription.endpoint,
      p256dh: btoa(String.fromCharCode(...new Uint8Array(pushSubscription.getKey('p256dh')))),
      auth: btoa(String.fromCharCode(...new Uint8Array(pushSubscription.getKey('auth'))))
    });

    showToast('¡Avisos activados! Recibirás notificaciones.', 'success');
    location.reload();

  } catch (err) {
    console.error('[Avisos] Error activando:', err);
    showToast('Error: ' + err.message, 'error');
    btn.disabled = false;
    btn.innerHTML = '<span class="btn-icon" aria-hidden="true">🔔</span><span class="btn-text">Activar avisos</span>';
  }
}

async function desuscribir() {
  if (!pushSubscription) return;

  const btn = document.querySelector('#desuscribirBtn');
  btn.disabled = true;
  btn.textContent = 'Desactivando...';

  try {
    await pushSubscription.unsubscribe();
    await api.post('/notificaciones/desuscribir', {
      endpoint: pushSubscription.endpoint
    });

    pushSubscription = null;
    showToast('Avisos desactivados', 'success');
    location.reload();
  } catch (err) {
    showToast('Error: ' + err.message, 'error');
    btn.disabled = false;
    btn.textContent = 'Desactivar avisos';
  }
}

async function probarNotificacion() {
  if (!pushSubscription) return;

  try {
    // Enviar notificación de prueba via backend
    await api.post('/notificaciones/probar', {
      endpoint: pushSubscription.endpoint
    });
    showToast('Notificación de prueba enviada', 'success');
  } catch (err) {
    showToast('Error: ' + err.message, 'error');
  }
}

async function marcarAlertaLeida(alertaId, recargar = true) {
  try {
    await api.post(`/notificaciones/alertas/${alertaId}/leer`);
    if (recargar) location.reload();
  } catch (err) {
    showToast('Error: ' + err.message, 'error');
  }
}

function getNotificationSettingsUrl() {
  // URLs para abrir configuración de notificaciones por navegador
  const ua = navigator.userAgent;
  if (ua.includes('Chrome') || ua.includes('Edg')) {
    return 'chrome://settings/content/notifications';
  }
  if (ua.includes('Firefox')) {
    return 'about:preferences#privacy';
  }
  if (ua.includes('Safari')) {
    return 'x-apple.systempreferences:com.apple.preference.notifications';
  }
  return '#';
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

// Utilidades
function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}

export default { renderAvisos, urlBase64ToUint8Array };