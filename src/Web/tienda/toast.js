/**
 * toast.js — Notificaciones toast accesibles
 * Usa variables CSS de theme.css, sin dependencias.
 */

let toastContainer = null;

/**
 * Obtiene o crea el contenedor de toasts
 */
function getContainer() {
  if (!toastContainer) {
    toastContainer = document.createElement('div');
    toastContainer.id = 'toast-container';
    toastContainer.setAttribute('role', 'region');
    toastContainer.setAttribute('aria-label', 'Notificaciones');
    toastContainer.setAttribute('aria-live', 'polite');
    document.body.appendChild(toastContainer);
  }
  return toastContainer;
}

/**
 * Muestra un toast
 * @param {string} message - Mensaje a mostrar
 * @param {Object} opts - { type: 'success'|'error'|'warning'|'info', duration: ms }
 */
export function showToast(message, opts = {}) {
  const { type = 'info', duration = 3000 } = opts;
  const container = getContainer();
  
  const toast = document.createElement('div');
  toast.className = `toast toast-${type}`;
  toast.setAttribute('role', 'status');
  toast.setAttribute('aria-live', 'polite');
  
  // Icono según tipo
  const icons = {
    success: '✓',
    error: '✕',
    warning: '⚠',
    info: 'ℹ'
  };
  
  toast.innerHTML = `
    <span class="toast-icon" aria-hidden="true">${icons[type] || icons.info}</span>
    <span class="toast-message">${escapeHtml(message)}</span>
    <button class="toast-close" aria-label="Cerrar" type="button">×</button>
  `;
  
  // Cerrar al clickear ×
  toast.querySelector('.toast-close').addEventListener('click', () => {
    hideToast(toast);
  });
  
  container.appendChild(toast);
  
  // Animar entrada
  requestAnimationFrame(() => toast.classList.add('show'));
  
  // Auto-hide
  if (duration > 0) {
    setTimeout(() => hideToast(toast), duration);
  }
  
  return toast;
}

/**
 * Oculta y elimina un toast
 */
function hideToast(toast) {
  if (!toast.classList.contains('show')) return;
  toast.classList.remove('show');
  setTimeout(() => toast.remove(), 200); // Esperar transición
}

/**
 * Helpers por tipo
 */
export const toast = {
  success: (msg, opts) => showToast(msg, { ...opts, type: 'success' }),
  error: (msg, opts) => showToast(msg, { ...opts, type: 'error' }),
  warning: (msg, opts) => showToast(msg, { ...opts, type: 'warning' }),
  info: (msg, opts) => showToast(msg, { ...opts, type: 'info' })
};

/**
 * Escapa HTML para prevenir XSS
 */
function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}