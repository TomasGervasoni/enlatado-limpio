/**
 * auth.js — Pantalla de login reutilizable con soporte 2FA (TOTP)
 * 
 * USO:
 *   import { renderLogin, onLoginSuccess } from '@shared/auth.js';
 *   renderLogin(containerElement, { 
 *     title: 'Caja', 
 *     onSuccess: (user) => { /* navegar a app *\/ } 
 *   });
 * 
 * CARACTERÍSTICAS:
 * - Formulario accesible (labels, autocomplete, ARIA)
 * - Paso 1: email + password (+ rememberMe)
 * - Paso 2 (condicional): código TOTP de 6 dígitos
 * - Paso 3 (setup inicial 2FA): muestra QR + código manual + input verificación
 * - Validación en cliente + errores del backend en español
 * - Sin innerHTML: usa createElement + textContent (seguro CSP)
 * - Estilos vía theme.css (variables CSS de marca)
 * - Dispara evento 'auth:login' al éxito para que la app reaccione
 * 
 * REFERENCIAS:
 * - Web Auth patterns: https://developer.mozilla.org/en-US/docs/Web/Security/Guidelines_for_Web_Authentication
 * - TOTP: https://datatracker.ietf.org/doc/html/rfc6238
 * - Accesibilidad formularios: https://www.w3.org/WAI/tutorials/forms/
 */

import { login, logout, verifyTotp, getTotpSetup, onAuthChange } from './api.js';

// Estado interno de la pantalla de login
let currentStep = 'credentials'; // 'credentials' | 'totp' | 'totp-setup'
let currentEmail = '';
let currentPassword = ''; // solo en memoria, para completar el alta del 2FA
let abortController = null;

/**
 * Crea un elemento con atributos y hijos de forma segura (sin innerHTML)
 * @param {string} tag - Tag HTML
 * @param {Object} attrs - Atributos { class, id, type, placeholder, etc }
 * @param {...(Node|string)} children - Nodos o strings (se convierten a textContent)
 */
function el(tag, attrs = {}, ...children) {
  const element = document.createElement(tag);
  for (const [key, value] of Object.entries(attrs)) {
    if (key === 'class') element.className = value;
    else if (key === 'dataset') Object.assign(element.dataset, value);
    else if (key.startsWith('on') && typeof value === 'function') {
      element.addEventListener(key.slice(2).toLowerCase(), value);
    } else {
      element.setAttribute(key, value);
    }
  }
  for (const child of children) {
    if (child instanceof Node) element.appendChild(child);
    else element.appendChild(document.createTextNode(String(child)));
  }
  return element;
}

/**
 * Crea un campo de formulario accesible (label + input + error)
 */
function createField({ type, name, label, placeholder, required, autocomplete, inputMode, pattern, value = '' }) {
  const wrapper = el('div', { class: 'form-field' });
  const labelEl = el('label', { for: name }, label);
  const input = el('input', {
    type,
    name,
    id: name,
    placeholder: placeholder || '',
    required: required ? '' : null,
    autocomplete,
    inputMode,
    pattern,
    value,
    class: 'form-input',
    'aria-describedby': `${name}-error`
  });
  const errorEl = el('div', { id: `${name}-error`, class: 'form-error', 'aria-live': 'polite' });
  wrapper.append(labelEl, input, errorEl);
  return { wrapper, input, errorEl };
}

/**
 * Muestra error en un campo
 */
function showFieldError(field, message) {
  field.errorEl.textContent = message;
  field.input.setAttribute('aria-invalid', 'true');
}

/**
 * Limpia error de un campo
 */
function clearFieldError(field) {
  field.errorEl.textContent = '';
  field.input.removeAttribute('aria-invalid');
}

/**
 * Renderiza el paso de credenciales (email + password)
 */
function renderCredentialsStep(form, { title, onSuccess }) {
  form.innerHTML = '';
  
  const heading = el('h1', { class: 'login-title' }, title || 'Iniciar sesión');
  
  const emailField = createField({
    type: 'email',
    name: 'email',
    label: 'Email',
    placeholder: 'tu@email.com',
    required: true,
    autocomplete: 'email'
  });
  
  const passwordField = createField({
    type: 'password',
    name: 'password',
    label: 'Contraseña',
    placeholder: '••••••••',
    required: true,
    autocomplete: 'current-password'
  });
  
  const rememberWrapper = el('div', { class: 'form-field form-field-checkbox' });
  const rememberInput = el('input', {
    type: 'checkbox',
    name: 'rememberMe',
    id: 'rememberMe',
    class: 'form-checkbox'
  });
  const rememberLabel = el('label', { for: 'rememberMe', class: 'form-checkbox-label' }, 'Recordarme 30 días');
  rememberWrapper.append(rememberInput, rememberLabel);
  
  const submitBtn = el('button', {
    type: 'submit',
    class: 'btn btn-primary btn-block',
    disabled: false
  }, 'Entrar');
  
  const errorBox = el('div', { class: 'login-error-box', role: 'alert', 'aria-live': 'assertive', hidden: '' });
  
  form.append(
    heading,
    emailField.wrapper,
    passwordField.wrapper,
    rememberWrapper,
    errorBox,
    submitBtn
  );
  
  // Focus en email al montar
  setTimeout(() => emailField.input.focus(), 0);
  
  // Handler submit
  if (form._alEnviar) form.removeEventListener('submit', form._alEnviar); // un solo handler por paso
  form.addEventListener('submit', form._alEnviar = async (e) => {
    e.preventDefault();
    clearFieldError(emailField);
    clearFieldError(passwordField);
    errorBox.hidden = true;
    errorBox.textContent = '';
    submitBtn.disabled = true;
    submitBtn.textContent = 'Entrando...';
    
    try {
      const result = await login(
        emailField.input.value.trim(),
        passwordField.input.value,
        null, // totpCode
        rememberInput.checked
      );
      
      if (result.requires2FA) {
        // Backend exige 2FA: ir al paso TOTP
        currentStep = 'totp';
        currentEmail = emailField.input.value.trim();
        currentPassword = passwordField.input.value;
        renderTotpStep(form, { title, onSuccess, isSetup: false });
      } else {
        // Login exitoso
        onSuccess?.(result.user);
      }
    } catch (err) {
      if (err.requires2FA) {
        // Error especial: requiere 2FA pero no se envió código (primer login con 2FA activado)
        currentStep = 'totp';
        currentEmail = emailField.input.value.trim();
        currentPassword = passwordField.input.value;
        // Con totpSetup es la primera vez (hay que escanear el QR); sin él, el usuario ya tiene 2FA y solo falta el código.
        renderTotpStep(form, { title, onSuccess, isSetup: !!err.totpSetup, totpSetup: err.totpSetup });
      } else {
        errorBox.hidden = false;
        errorBox.textContent = err.message || 'Error al iniciar sesión';
        // Enfocar primer campo con error
        if (err.message?.includes('Email') || err.message?.includes('email')) emailField.input.focus();
        else passwordField.input.focus();
      }
    } finally {
      submitBtn.disabled = false;
      submitBtn.textContent = 'Entrar';
    }
  });
}

/**
 * Renderiza el paso TOTP (código de 6 dígitos)
 */
function renderTotpStep(form, { title, onSuccess, isSetup, totpSetup }) {
  form.innerHTML = '';
  
  const heading = el('h1', { class: 'login-title' }, title || 'Iniciar sesión');
  const subtitle = el('p', { class: 'login-subtitle' }, 
    isSetup 
      ? 'Escaneá el código QR con tu app de autenticación (Google Authenticator, Authy, etc.) y ingresá el código de 6 dígitos.'
      : 'Ingresá el código de 6 dígitos de tu app de autenticación.'
  );
  
  // Si es setup inicial, mostramos QR
  if (isSetup && totpSetup) {
    const qrWrapper = el('div', { class: 'totp-qr-wrapper' });
    const qrImg = el('img', {
      src: totpSetup.qrCodeUrl,
      alt: 'Código QR para configurar 2FA',
      class: 'totp-qr'
    });
    const manualKey = el('div', { class: 'totp-manual-key' });
    manualKey.append(
      el('span', { class: 'totp-manual-label' }, 'Clave manual: '),
      el('code', { class: 'totp-manual-code' }, totpSetup.manualEntryKey),
      el('button', { 
        type: 'button', 
        class: 'btn btn-ghost btn-sm',
        onclick: () => {
          navigator.clipboard.writeText(totpSetup.manualEntryKey);
          const btn = manualKey.querySelector('button');
          const original = btn.textContent;
          btn.textContent = '¡Copiado!';
          setTimeout(() => btn.textContent = original, 2000);
        }
      }, 'Copiar')
    );
    qrWrapper.append(qrImg, manualKey);
    form.append(heading, subtitle, qrWrapper);
  } else {
    form.append(heading, subtitle);
  }
  
  const totpField = createField({
    type: 'text',
    name: 'totpCode',
    label: 'Código de 6 dígitos',
    placeholder: '000000',
    required: true,
    autocomplete: 'one-time-code',
    inputMode: 'numeric',
    pattern: '[0-9]{6}'
  });
  
  // Auto-format: solo números, max 6
  totpField.input.addEventListener('input', (e) => {
    e.target.value = e.target.value.replace(/\D/g, '').slice(0, 6);
  });
  
  const submitBtn = el('button', {
    type: 'submit',
    class: 'btn btn-primary btn-block'
  }, isSetup ? 'Activar 2FA' : 'Verificar');
  
  const backBtn = el('button', {
    type: 'button',
    class: 'btn btn-secondary btn-block',
    onclick: () => {
      currentStep = 'credentials';
      renderCredentialsStep(form, { title, onSuccess });
    }
  }, 'Volver');
  
  const errorBox = el('div', { class: 'login-error-box', role: 'alert', 'aria-live': 'assertive', hidden: '' });
  
  form.append(totpField.wrapper, errorBox, submitBtn, backBtn);
  
  setTimeout(() => totpField.input.focus(), 0);
  
  if (form._alEnviar) form.removeEventListener('submit', form._alEnviar); // un solo handler por paso
  form.addEventListener('submit', form._alEnviar = async (e) => {
    e.preventDefault();
    clearFieldError(totpField);
    errorBox.hidden = true;
    errorBox.textContent = '';
    submitBtn.disabled = true;
    submitBtn.textContent = isSetup ? 'Activando...' : 'Verificando...';
    
    try {
      const codigo = totpField.input.value.trim();
      if (isSetup) await verifyTotp(codigo, currentEmail, currentPassword); // activa el 2FA y entra
      else await login(currentEmail, currentPassword, codigo);               // usuario con 2FA ya activo
      currentPassword = '';
      onSuccess?.(null); // El listener onAuthChange ya notificará el user
    } catch (err) {
      errorBox.hidden = false;
      errorBox.textContent = err.message || 'Código inválido';
      totpField.input.focus();
      totpField.input.select();
    } finally {
      submitBtn.disabled = false;
      submitBtn.textContent = isSetup ? 'Activar 2FA' : 'Verificar';
    }
  });
}

/**
 * Renderiza la pantalla de login completa en el contenedor dado
 * @param {HTMLElement} container - Elemento donde montar el login (ej: document.body o <main>)
 * @param {Object} options
 *   - title: string - Título de la app (ej: 'Caja', 'Dueño', 'Tienda')
 *   - onSuccess: Function(user) - Callback al login exitoso
 *   - brand: Object - Opcional, datos de marca para logo (si no se usa apply-brand.js)
 */
export function renderLogin(container, { title, onSuccess, brand } = {}) {
  // Limpiar contenedor
  container.innerHTML = '';
  
  // Pantalla completa centrada
  const wrapper = el('div', { class: 'login-wrapper' });
  const card = el('div', { class: 'login-card', role: 'main' });
  
  // Logo + nombre
  const header = el('div', { class: 'login-header' });
  if (brand?.logo?.svg) {
    header.append(el('img', { 
      src: brand.logo.svg, 
      alt: brand.logo.alt || brand.nombre || 'Logo',
      class: 'login-logo'
    }));
  }
  header.append(el('h1', { class: 'login-brand-title' }, brand?.nombre || title || 'Ecommerce'));
  
  // Formulario
  const form = el('form', { 
    class: 'login-form', 
    novalidate: '',
    autocomplete: 'on'
  });
  
  // Footer con links (opcional)
  const footer = el('div', { class: 'login-footer' });
  footer.append(
    el('a', { href: '#', class: 'login-link' }, '¿Olvidaste tu contraseña?')
  );
  
  card.append(header, form, footer);
  wrapper.appendChild(card);
  container.appendChild(wrapper);
  
  // Empezar con paso de credenciales
  currentStep = 'credentials';
  renderCredentialsStep(form, { title, onSuccess });
  
  // Cleanup function para remover listeners si se desmonta
  return {
    destroy: () => {
      container.innerHTML = '';
    }
  };
}

/**
 * Helper para apps: muestra login si no hay sesión, sino ejecuta callback
 * @param {HTMLElement} container 
 * @param {Object} options - Same as renderLogin + appInit: Function(user)
 */
export function requireAuth(container, { title, appInit, brand } = {}) {
  // Verificar si ya hay sesión válida
  // NOTA: api.js expone isAuthenticated() pero necesita import
  // Usamos event listener para estado reactivo
  
  let loginDestroyed = false;
  
  const checkAuth = async () => {
    // Import dinámico para evitar circular deps
    const { isAuthenticated, getUser, onAuthChange } = await import('./api.js');
    
    if (isAuthenticated()) {
      const user = getUser();
      if (user) {
        appInit?.(user);
        return;
      }
    }
    
    // No hay sesión: mostrar login
    const loginApi = await import('./api.js');
    const destroy = renderLogin(container, {
      title,
      brand,
      onSuccess: (user) => {
        loginDestroyed = true;
        appInit?.(user || loginApi.getUser());
      }
    });
    
    // Escuchar cambios de auth (logout desde otra pestaña, etc.)
    const unsubscribe = loginApi.onAuthChange((state) => {
      if (state.accessToken && !loginDestroyed) {
        unsubscribe();
        loginDestroyed = true;
        appInit?.(state.user);
      }
    });
  };
  
  checkAuth();
  
  return {
    destroy: () => { loginDestroyed = true; }
  };
}

/**
 * Componente: Botón de logout con menú de usuario
 * @param {HTMLElement} container - Donde montar el botón
 * @param {Object} user - Usuario actual (de getUser())
 * @param {Function} onLogout - Callback al hacer logout
 */
export function renderUserMenu(container, user, onLogout) {
  const wrapper = el('div', { class: 'user-menu' });
  const trigger = el('button', { 
    class: 'user-menu-trigger btn btn-ghost',
    'aria-expanded': 'false',
    'aria-haspopup': 'true'
  });
  
  trigger.append(
    el('span', { class: 'user-avatar' }, user?.nombreCompleto?.[0]?.toUpperCase() || 'U'),
    el('span', { class: 'user-name' }, user?.nombreCompleto || user?.email || 'Usuario'),
    el('span', { class: 'user-chevron' }, '▼')
  );
  
  const dropdown = el('div', { class: 'user-menu-dropdown', hidden: '', role: 'menu' });
  dropdown.append(
    el('div', { class: 'user-menu-header' },
      el('strong', {}, user?.nombreCompleto || 'Usuario'),
      el('small', {}, user?.email)
    ),
    el('hr', { class: 'user-menu-divider' }),
    el('button', { 
      class: 'user-menu-item', 
      role: 'menuitem',
      onclick: async () => { await logout(); onLogout?.(); }
    }, 'Cerrar sesión')
  );
  
  let open = false;
  const toggle = () => {
    open = !open;
    trigger.setAttribute('aria-expanded', open);
    dropdown.hidden = !open;
  };
  
  trigger.addEventListener('click', toggle);
  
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
  
  return { destroy: () => wrapper.remove() };
}

export default { renderLogin, requireAuth, renderUserMenu };