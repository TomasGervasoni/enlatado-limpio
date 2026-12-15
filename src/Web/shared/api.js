/**
 * api.js — Cliente HTTP para /api/v1 (mismo origen: el front lo sirve la API)
 * 
 * CARACTERÍSTICAS:
 * - JWT en memoria (Access Token) + Refresh Token en memoria (NO en localStorage por seguridad)
 * - Refresh automático transparente al recibir 401
 * - Manejo de 2FA: si login devuelve Requires2FA=true, expone totpSetup para mostrar QR
 * - Errores con mensajes en español (ProblemDetails RFC 7807 + fallback)
 * - Compatible con CSP: sin eval, sin inline scripts, solo fetch nativo
 * - Base URL configurable (por defecto '/api/v1' mismo origen)
 * 
 * FLUJO AUTH (ver Features/Auth/AuthModule.cs):
 * 1. POST /auth/login { email, password, totpCode?, rememberMe? }
 *    - Si requiere 2FA y no se envió código → 200 con { requires2FA: true, totpSetup }
 *    - Si requiere 2FA y código inválido → 401
 *    - Éxito → 200 con { accessToken, refreshToken, expiresIn }
 * 2. POST /auth/refresh { refreshToken } → nuevo accessToken + refreshToken (rotación)
 * 3. POST /auth/logout { refreshToken } → revoca refresh token
 * 4. GET /auth/me → info del usuario autenticado
 * 
 * REFERENCIAS:
 * - Fetch API: https://developer.mozilla.org/en-US/docs/Web/API/Fetch_API
 * - JWT: https://datatracker.ietf.org/doc/html/rfc7519
 * - ProblemDetails: https://datatracker.ietf.org/doc/html/rfc7807
 * - OAuth 2.0 Token Refresh: https://datatracker.ietf.org/doc/html/rfc6749#section-6
 */

// Estado de autenticación EN MEMORIA (no persiste al cerrar pestaña)
// Exportado para testing (no usar directamente en producción)
export let authState = {
  accessToken: null,      // JWT de 15 min (RS256)
  refreshToken: null,     // Token opaco rotativo de 30 días
  expiresAt: 0,           // timestamp ms cuando expira accessToken
  user: null,             // { id, email, nombreCompleto, rol, empresaId, sucursalId, ... }
  totpSetup: null         // { secret, qrCodeUrl, manualEntryKey } si requiere 2FA setup
};

// Listeners para cambios de estado auth (UI reactiva)
const authListeners = new Set();

function notifyAuthChange() {
  for (const listener of authListeners) {
    listener({ ...authState });
  }
}

/**
 * Suscribe a cambios de authState
 * @param {Function} listener - Recibe copia del estado actual
 * @returns {Function} unsubscribe
 */
export function onAuthChange(listener) {
  authListeners.add(listener);
  // Notificar estado actual inmediatamente
  listener({ ...authState });
  return () => authListeners.delete(listener);
}

/**
 * Verifica si el access token sigue válido (con margen de 30s)
 * Retorna boolean explícito
 */
function isTokenValid() {
  return Boolean(authState.accessToken && Date.now() < authState.expiresAt - 30_000);
}

/**
 * Decodifica JWT (solo payload, sin verificar firma — el backend ya lo validó)
 * Útil para leer claims (rol, sucursal_id, permisos) en el frontend
 */
export function parseJwt(token) {
  try {
    const base64Url = token.split('.')[1];
    const base64 = base64Url.replace(/-/g, '+').replace(/_/g, '/');
    const jsonPayload = decodeURIComponent(
      atob(base64).split('').map(c => '%' + ('00' + c.charCodeAt(0).toString(16)).slice(-2)).join('')
    );
    return JSON.parse(jsonPayload);
  } catch {
    return null;
  }
}

/**
 * Headers base para todas las requests
 */
function getHeaders(includeAuth = true) {
  const headers = {
    'Content-Type': 'application/json',
    'Accept': 'application/json'
  };
  if (includeAuth && authState.accessToken) {
    headers['Authorization'] = `Bearer ${authState.accessToken}`;
  }
  return headers;
}

/**
 * Maneja respuesta del backend: parsea JSON, lanza error con mensaje en español si no ok
 * Backend devuelve ProblemDetails (RFC 7807) en errores: { title, detail, status, type, instance }
 */
async function handleResponse(response) {
  const contentType = response.headers.get('content-type') || '';
  const isJson = contentType.includes('application/json');
  const data = isJson ? await response.json().catch(() => null) : await response.text().catch(() => null);
  
  if (response.ok) {
    return data;
  }
  
  // Construir mensaje de error en español
  let message = 'Error desconocido';
  if (data) {
    // ProblemDetails estándar
    if (data.detail) message = data.detail;
    else if (data.title) message = data.title;
    else if (data.message) message = data.message; // fallback
    else if (typeof data === 'string') message = data;
  } else if (response.status === 401) {
    message = 'Sesión expirada o credenciales inválidas. Iniciá sesión de nuevo.';
  } else if (response.status === 403) {
    message = 'No tenés permisos para esta acción.';
  } else if (response.status === 404) {
    message = 'El recurso solicitado no existe.';
  } else if (response.status >= 500) {
    message = 'Error del servidor. Intentá más tarde.';
  }
  
  const error = new Error(message);
  error.status = response.status;
  error.data = data;
  throw error;
}

/**
 * Request genérica con refresh automático en 401
 * @param {string} path - Ruta relativa a /api/v1 (ej: '/productos')
 * @param {RequestInit} options - Opciones fetch
 * @param {boolean} retry - Si ya se intentó refresh (evita bucle infinito)
 */
async function request(path, options = {}, retry = false) {
  const url = `/api/v1${path}`;
  const response = await fetch(url, {
    ...options,
    headers: {
      ...getHeaders(options.auth !== false),
      ...options.headers
    },
    credentials: 'same-origin' // Cookies si las usara el backend (no es el caso, pero seguro)
  });
  
  // 401 + refresh token disponible + no reintentamos aún → refrescar y reintentar
  if (response.status === 401 && authState.refreshToken && !retry) {
    const refreshed = await refreshAccessToken();
    if (refreshed) {
      return request(path, options, true); // Reintentar UNA vez
    }
    // Refresh falló → logout y lanzar error
    clearAuth();
    notifyAuthChange();
    throw new Error('Sesión expirada. Iniciá sesión de nuevo.');
  }
  
  return handleResponse(response);
}

/**
 * Refresh del access token usando el refresh token opaco
 * Backend rota el refresh token (invalidando el anterior) y devuelve nuevo par
 */
async function refreshAccessToken() {
  try {
    const data = await fetch('/api/v1/auth/refresh', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken: authState.refreshToken }),
      credentials: 'same-origin'
    }).then(handleResponse);
    
    setAuth(data);
    return true;
  } catch {
    return false;
  }
}

/**
 * Guarda tokens y usuario en memoria, calcula expiración
 * @param {Object} data - TokenResponse del backend { accessToken, refreshToken, expiresIn, user? }
 */
function setAuth(data) {
  authState.accessToken = data.accessToken;
  authState.refreshToken = data.refreshToken;
  authState.expiresAt = Date.now() + (data.expiresIn || 900) * 1000; // expiresIn en segundos
  
  // Decodificar JWT para obtener user info si no viene en respuesta
  if (!authState.user && data.accessToken) {
    authState.user = parseJwt(data.accessToken);
  }
  
  // Guardar TOTP setup si viene (login requiere 2FA)
  if (data.totpSetup) {
    authState.totpSetup = data.totpSetup;
  }
  
  notifyAuthChange();
}

/**
 * Limpia estado de auth (logout)
 */
function clearAuth() {
  authState = {
    accessToken: null,
    refreshToken: null,
    expiresAt: 0,
    user: null,
    totpSetup: null
  };
}

/* ============================================================================
   API PÚBLICA — Métodos de autenticación
   ============================================================================ */

/**
 * Login con email/contraseña. Maneja flujo 2FA:
 * - Si backend devuelve requires2FA=true → NO setea tokens, guarda totpSetup y lanza error especial
 * - Si login ok → setea tokens y usuario
 * @returns {Object} { requires2FA: boolean, totpSetup?, user? }
 */
export async function login(email, password, totpCode = null, rememberMe = false) {
  const body = { email: email.trim().toLowerCase(), password };
  if (totpCode) body.totpCode = totpCode;
  if (rememberMe) body.rememberMe = true;
  
  const data = await request('/auth/login', {
    method: 'POST',
    body: JSON.stringify(body),
    auth: false // login no lleva Authorization header
  });
  
  // Backend devuelve Requires2FA=true sin tokens si falta código 2FA
  if (data.requires2FA) {
    authState.totpSetup = data.totpSetup;
    notifyAuthChange();
    const error = new Error('Se requiere autenticación de dos factores');
    error.requires2FA = true;
    error.totpSetup = data.totpSetup;
    throw error;
  }
  
  setAuth(data);
  return { user: authState.user };
}

/**
 * Verifica código TOTP (setup inicial o login 2FA)
 * Si es setup: backend marca TotpSecret.Verificado=true y devuelve 200
 * Si es login: backend devuelve tokens normales
 */
export async function verifyTotp(code, email = null, password = null) {
  // Alta inicial: todavía no hay token, el servidor valida email + contraseña + código y devuelve los tokens.
  const body = { code };
  if (email && password) { body.email = email.trim().toLowerCase(); body.password = password; }
  const data = await request('/auth/2fa/verify', {
    method: 'POST',
    body: JSON.stringify(body),
    auth: !(email && password)
  });
  
  // Si venía de login 2FA, data trae tokens
  if (data.accessToken) {
    setAuth(data);
  }
  // Limpiar totpSetup ya usado
  authState.totpSetup = null;
  notifyAuthChange();
  return data;
}

/**
 * Inicia setup de 2FA (usuario autenticado) → devuelve QR y secret
 */
export async function setupTotp() {
  const data = await request('/auth/2fa/setup', { method: 'POST' });
  authState.totpSetup = data;
  notifyAuthChange();
  return data;
}

/**
 * Refresh manual (útil para testing o keep-alive)
 */
export async function refresh() {
  return refreshAccessToken();
}

/**
 * Logout: revoca refresh token en backend y limpia estado local
 */
export async function logout() {
  if (authState.refreshToken) {
    try {
      await request('/auth/logout', {
        method: 'POST',
        body: JSON.stringify({ refreshToken: authState.refreshToken })
      });
    } catch {
      // Ignorar error de red; limpiamos local igual
    }
  }
  clearAuth();
  notifyAuthChange();
}

/**
 * Obtiene perfil del usuario actual (GET /auth/me)
 */
export async function getMe() {
  const data = await request('/auth/me');
  authState.user = data;
  notifyAuthChange();
  return data;
}

/**
 * Cambio de contraseña (usuario autenticado)
 */
export async function changePassword(currentPassword, newPassword) {
  return request('/auth/change-password', {
    method: 'POST',
    body: JSON.stringify({ currentPassword, newPassword })
  });
}

/* ============================================================================
   API PÚBLICA — Helpers de estado
   ============================================================================ */

export function getAccessToken() { return authState.accessToken; }
export function getRefreshToken() { return authState.refreshToken; }
export function getUser() { return authState.user; }
export function getTotpSetup() { return authState.totpSetup; }
export function isAuthenticated() { return isTokenValid(); }
export function hasRole(...roles) { 
  const user = authState.user;
  return Boolean(user && roles.includes(user.rol)); 
}
export function hasPermission(...perms) { 
  const user = authState.user;
  return Boolean(user && perms.some(p => user.permisos?.includes(p))); 
}

/* ============================================================================
   API PÚBLICA — Métodos HTTP genéricos (para endpoints de negocio)
   ============================================================================ */

export const api = {
  get: (path, options) => request(path, { method: 'GET', ...options }),
  post: (path, body, options) => request(path, { method: 'POST', body: JSON.stringify(body), ...options }),
  put: (path, body, options) => request(path, { method: 'PUT', body: JSON.stringify(body), ...options }),
  patch: (path, body, options) => request(path, { method: 'PATCH', body: JSON.stringify(body), ...options }),
  delete: (path, options) => request(path, { method: 'DELETE', ...options })
};

/* ============================================================================
   INICIALIZACIÓN — Intenta restaurar sesión al cargar (si hay refreshToken guardado)
   NOTA: En esta implementación NO persistimos refreshToken en localStorage por seguridad.
   Si querés persistencia entre pestañas, guardalo en localStorage (con riesgos XSS) 
   o usá cookies HttpOnly+Secure+SameSite=Strict desde el backend.
   ============================================================================ */

// Exportamos todo como default también para compatibilidad
export default {
  login,
  logout,
  verifyTotp,
  setupTotp,
  getMe,
  changePassword,
  refresh,
  onAuthChange,
  getAccessToken,
  getRefreshToken,
  getUser,
  getTotpSetup,
  isAuthenticated,
  hasRole,
  hasPermission,
  api,
  parseJwt,
  // Solo para testing: resetea estado auth
  __testResetAuthState: () => {
    authState = {
      accessToken: null,
      refreshToken: null,
      expiresAt: 0,
      user: null,
      totpSetup: null
    };
    authListeners.clear();
  }
};