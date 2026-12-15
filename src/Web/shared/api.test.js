/**
 * Tests para api.js (Vitest + jsdom)
 * 
 * REFERENCIAS:
 * - Vitest: https://vitest.dev/
 * - jsdom: https://github.com/jsdom/jsdom
 * - Testing async: https://vitest.dev/guide/async.html
 */

import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import apiModule, {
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
  parseJwt
} from './api.js';

// Extraer función de testing del default export
const __testResetAuthState = apiModule.__testResetAuthState;

// Mock fetch global
global.fetch = vi.fn();

// Helper para crear response mock
function mockResponse(data, ok = true, status = 200) {
  return Promise.resolve({
    ok,
    status,
    headers: new Headers({ 'content-type': 'application/json' }),
    json: () => Promise.resolve(data),
    text: () => Promise.resolve(JSON.stringify(data))
  });
}

function mockError(status, message) {
  return Promise.resolve({
    ok: false,
    status,
    headers: new Headers({ 'content-type': 'application/json' }),
    json: () => Promise.resolve({ detail: message }),
    text: () => Promise.resolve(JSON.stringify({ detail: message }))
  });
}

describe('api.js - Cliente HTTP y Auth', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    // Reset auth state usando función de testing
    __testResetAuthState();
    
    // Mock Date.now para expiración predecible
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-01-15T10:00:00Z'));
  });
  
  afterEach(() => {
    vi.useRealTimers();
  });
  
  describe('parseJwt', () => {
    it('decodifica un JWT válido y retorna payload', () => {
      // Header: { alg: 'RS256', typ: 'JWT' }
      // Payload: { sub: '123', role: 'Admin', sucursal_id: 1 }
      const token = 'eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjMiLCJyb2xlIjoiQWRtaW4iLCJzdWN1cnNhbF9pZCI6MX0.fake-signature';
      const payload = parseJwt(token);
      
      expect(payload).toEqual({ sub: '123', role: 'Admin', sucursal_id: 1 });
    });
    
    it('retorna null para token inválido', () => {
      expect(parseJwt('invalid')).toBeNull();
      expect(parseJwt('')).toBeNull();
      expect(parseJwt('a.b')).toBeNull();
    });
  });
  
  describe('login', () => {
    it('login exitoso guarda tokens y usuario', async () => {
      const tokenResponse = {
        accessToken: 'access-token-123',
        refreshToken: 'refresh-token-456',
        expiresIn: 900
      };
      global.fetch.mockResolvedValueOnce(mockResponse(tokenResponse));
      
      const result = await login('user@test.com', 'password123');
      
      expect(global.fetch).toHaveBeenCalledWith('/api/v1/auth/login', expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ email: 'user@test.com', password: 'password123' })
      }));
      
      expect(getAccessToken()).toBe('access-token-123');
      expect(getRefreshToken()).toBe('refresh-token-456');
      expect(isAuthenticated()).toBe(true);
      expect(result.user).toBeDefined();
    });
    
    it('login con rememberMe=true envía el flag', async () => {
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'a', refreshToken: 'r', expiresIn: 900
      }));
      
      await login('user@test.com', 'password', null, true);
      
      expect(global.fetch).toHaveBeenCalledWith('/api/v1/auth/login', expect.objectContaining({
        body: JSON.stringify({ email: 'user@test.com', password: 'password', rememberMe: true })
      }));
    });
    
    it('login que requiere 2FA lanza error con requires2FA=true y totpSetup', async () => {
      global.fetch.mockResolvedValueOnce(mockResponse({
        requires2FA: true,
        totpSetup: { secret: 'ABC123', qrCodeUrl: 'otpauth://...', manualEntryKey: 'ABC123' }
      }));
      
      await expect(login('admin@test.com', 'password')).rejects.toMatchObject({
        requires2FA: true,
        totpSetup: expect.objectContaining({ secret: 'ABC123' })
      });
      
      expect(getTotpSetup()).toEqual({ secret: 'ABC123', qrCodeUrl: 'otpauth://...', manualEntryKey: 'ABC123' });
      expect(isAuthenticated()).toBe(false); // No hay accessToken aún
    });
    
    it('login con credenciales inválidas lanza error en español', async () => {
      global.fetch.mockResolvedValueOnce(mockError(401, 'Credenciales inválidas o sesión no válida.'));
      
      await expect(login('user@test.com', 'wrong')).rejects.toThrow('Credenciales inválidas o sesión no válida.');
      expect(isAuthenticated()).toBe(false);
    });
  });
  
  describe('verifyTotp', () => {
    it('verifica TOTP y limpia totpSetup', async () => {
      // Simular que ya hay totpSetup de login previo usando login que falla con 2FA
      global.fetch.mockResolvedValueOnce(mockResponse({
        requires2FA: true,
        totpSetup: { secret: 'ABC', qrCodeUrl: '', manualEntryKey: 'ABC' }
      }));
      
      try {
        await login('user@test.com', 'password');
      } catch (e) {
        // Se espera error requires2FA
      }
      
      expect(getTotpSetup()).not.toBeNull();
      
      global.fetch.mockResolvedValueOnce(mockResponse({ message: '2FA activado' }));
      
      await verifyTotp('123456');
      
      expect(global.fetch).toHaveBeenCalledWith('/api/v1/auth/2fa/verify', expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ code: '123456' })
      }));
      expect(getTotpSetup()).toBeNull();
    });
  });
  
  describe('refresh', () => {
    it('refresca access token y rota refresh token', async () => {
      // Setup: login exitoso
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'old-access',
        refreshToken: 'old-refresh',
        expiresIn: 900
      }));
      await login('user@test.com', 'password');
      
      // Avanzar tiempo para simular token casi expirado
      vi.advanceTimersByTime(890 * 1000);
      
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'new-access',
        refreshToken: 'new-refresh',
        expiresIn: 900
      }));
      
      const result = await refresh();
      
      expect(global.fetch).toHaveBeenCalledWith('/api/v1/auth/refresh', expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ refreshToken: 'old-refresh' })
      }));
      expect(getAccessToken()).toBe('new-access');
      expect(getRefreshToken()).toBe('new-refresh');
      expect(result).toBe(true);
    });
    
    it('retorna false si refresh falla', async () => {
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'old-access',
        refreshToken: 'old-refresh',
        expiresIn: 900
      }));
      await login('user@test.com', 'password');
      
      global.fetch.mockResolvedValueOnce(mockError(401, 'Refresh token inválido'));
      
      const result = await refresh();
      expect(result).toBe(false);
    });
  });
  
  describe('logout', () => {
    it('revoca refresh token en backend y limpia estado local', async () => {
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'access',
        refreshToken: 'refresh-to-revoke',
        expiresIn: 900
      }));
      await login('user@test.com', 'password');
      
      global.fetch.mockResolvedValueOnce(mockResponse({}));
      
      await logout();
      
      expect(global.fetch).toHaveBeenCalledWith('/api/v1/auth/logout', expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ refreshToken: 'refresh-to-revoke' })
      }));
      expect(getAccessToken()).toBeNull();
      expect(getRefreshToken()).toBeNull();
      expect(getUser()).toBeNull();
      expect(isAuthenticated()).toBe(false);
    });
    
    it('limpia estado local aunque fallen la request', async () => {
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'access',
        refreshToken: 'refresh',
        expiresIn: 900
      }));
      await login('user@test.com', 'password');
      
      global.fetch.mockRejectedValueOnce(new Error('Network error'));
      
      await logout();
      
      expect(getAccessToken()).toBeNull();
      expect(getRefreshToken()).toBeNull();
    });
  });
  
  describe('getMe', () => {
    it('obtiene perfil de usuario autenticado', async () => {
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'valid-token',
        refreshToken: 'refresh',
        expiresIn: 900
      }));
      await login('user@test.com', 'password');
      
      const userData = { id: 1, email: 'user@test.com', nombreCompleto: 'Juan', rol: 'Admin' };
      global.fetch.mockResolvedValueOnce(mockResponse(userData));
      
      const result = await getMe();
      
      expect(global.fetch).toHaveBeenCalledWith('/api/v1/auth/me', expect.objectContaining({
        headers: expect.objectContaining({ Authorization: 'Bearer valid-token' })
      }));
      expect(result).toEqual(userData);
      expect(getUser()).toEqual(userData);
    });
  });
  
  describe('changePassword', () => {
    it('cambia contraseña enviando actual y nueva', async () => {
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'valid-token',
        refreshToken: 'refresh',
        expiresIn: 900
      }));
      await login('user@test.com', 'password');
      
      global.fetch.mockResolvedValueOnce(mockResponse({}));
      
      await changePassword('oldPass123', 'newPass456');
      
      expect(global.fetch).toHaveBeenCalledWith('/api/v1/auth/change-password', expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ currentPassword: 'oldPass123', newPassword: 'newPass456' })
      }));
    });
  });
  
  describe('onAuthChange', () => {
    it('notifica cambios de estado inmediatamente y en futuros', async () => {
      const listener = vi.fn();
      const unsubscribe = onAuthChange(listener);
      
      // Llamado inmediatamente con estado inicial
      expect(listener).toHaveBeenCalledTimes(1);
      expect(listener).toHaveBeenCalledWith(expect.objectContaining({
        accessToken: null,
        user: null
      }));
      
      // Simular login cambiando estado internamente
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'new-token',
        refreshToken: 'new-refresh',
        expiresIn: 900
      }));
      await login('user@test.com', 'password');
      
      expect(listener).toHaveBeenCalledWith(expect.objectContaining({
        accessToken: 'new-token'
      }));
      
      unsubscribe();
    });
    
    it('unsubscribe remueve listener', async () => {
      const listener = vi.fn();
      const unsubscribe = onAuthChange(listener);
      unsubscribe();
      
      // Login no debe llamar al listener removido
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'token',
        refreshToken: 'refresh',
        expiresIn: 900
      }));
      await login('user@test.com', 'password');
      
      expect(listener).toHaveBeenCalledTimes(1); // Solo la llamada inicial
    });
  });
  
  describe('hasRole / hasPermission', () => {
    beforeEach(async () => {
      // Login con usuario Admin con permisos
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'admin-token',
        refreshToken: 'refresh',
        expiresIn: 900
      }));
      await login('admin@test.com', 'password');
      
      // Mock parseJwt para retornar user con rol y permisos
      vi.spyOn(apiModule, 'parseJwt').mockReturnValue({
        id: 1,
        rol: 'Admin',
        permisos: ['ventas.crear', 'productos.ver', 'reportes.ver']
      });
      // Re-ejecutar getMe para actualizar user
      global.fetch.mockResolvedValueOnce(mockResponse({
        id: 1,
        email: 'admin@test.com',
        nombreCompleto: 'Admin User',
        rol: 'Admin',
        permisos: ['ventas.crear', 'productos.ver', 'reportes.ver']
      }));
      await getMe();
    });
    
    it('hasRole retorna true si usuario tiene el rol', () => {
      expect(hasRole('Admin')).toBe(true);
      expect(hasRole('SuperAdmin')).toBe(false);
      expect(hasRole('Admin', 'Vendedor')).toBe(true);
    });
    
    it('hasRole retorna false si no hay usuario', () => {
      __testResetAuthState();
      expect(hasRole('Admin')).toBe(false);
    });
    
    it('hasPermission retorna true si usuario tiene el permiso', () => {
      expect(hasPermission('ventas.crear')).toBe(true);
      expect(hasPermission('productos.ver')).toBe(true);
      expect(hasPermission('ventas.crear', 'caja.operar')).toBe(true);
    });
    
    it('hasPermission retorna false si no tiene el permiso', () => {
      expect(hasPermission('caja.operar')).toBe(false);
    });
  });
  
  describe('api helpers (get/post/put/delete)', () => {
    beforeEach(async () => {
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'valid-token',
        refreshToken: 'refresh',
        expiresIn: 900
      }));
      await login('user@test.com', 'password');
    });
    
    it('api.get envía GET con Authorization', async () => {
      global.fetch.mockResolvedValueOnce(mockResponse({ data: 'test' }));
      
      const result = await api.get('/productos');
      
      expect(global.fetch).toHaveBeenCalledWith('/api/v1/productos', expect.objectContaining({
        method: 'GET',
        headers: expect.objectContaining({ Authorization: 'Bearer valid-token' })
      }));
      expect(result).toEqual({ data: 'test' });
    });
    
    it('api.post envía body JSON', async () => {
      global.fetch.mockResolvedValueOnce(mockResponse({ id: 1 }));
      
      await api.post('/ventas', { total: 100 });
      
      expect(global.fetch).toHaveBeenCalledWith('/api/v1/ventas', expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ total: 100 })
      }));
    });
  });
  
  describe('Auto-refresh en 401', () => {
    it('reintenta request con nuevo token tras 401', async () => {
      // Setup: login exitoso
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'expired-token',
        refreshToken: 'valid-refresh',
        expiresIn: 900
      }));
      await login('user@test.com', 'password');
      
      // Avanzar tiempo para que token esté expirado
      vi.advanceTimersByTime(1000 * 1000);
      
      // Primer llamado (api.get): 401
      // Segundo llamado (refresh): éxito
      // Tercer llamado (retry api.get): éxito
      global.fetch
        .mockResolvedValueOnce(mockError(401, 'No autorizado'))
        .mockResolvedValueOnce(mockResponse({ 
          accessToken: 'new-access', 
          refreshToken: 'new-refresh', 
          expiresIn: 900 
        }))
        .mockResolvedValueOnce(mockResponse({ data: 'ok' }));
      
      const result = await api.get('/productos');
      
      // login (1) + api.get 401 (1) + refresh (1) + retry api.get (1) = 4 total
      expect(global.fetch).toHaveBeenCalledTimes(4);
      expect(result).toEqual({ data: 'ok' });
      expect(getAccessToken()).toBe('new-access');
    });
    
    it('logout si refresh también falla', async () => {
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'expired',
        refreshToken: 'also-expired',
        expiresIn: 900
      }));
      await login('user@test.com', 'password');
      
      vi.advanceTimersByTime(1000 * 1000);
      
      global.fetch
        .mockResolvedValueOnce(mockError(401, 'No autorizado'))
        .mockResolvedValueOnce(mockError(401, 'Refresh inválido'));
      
      await expect(api.get('/productos')).rejects.toThrow('Sesión expirada');
      expect(getAccessToken()).toBeNull();
    });
  });
  
  describe('Error messages en español', () => {
    it('login con credenciales inválidas usa detail del backend', async () => {
      global.fetch.mockResolvedValueOnce(mockError(401, 'Credenciales inválidas o sesión no válida.'));
      
      await expect(login('user@test.com', 'wrong')).rejects.toThrow('Credenciales inválidas o sesión no válida.');
    });
    
    it('usa detail del backend si viene en ProblemDetails (endpoint autenticado)', async () => {
      // Setup auth
      global.fetch.mockResolvedValueOnce(mockResponse({
        accessToken: 'token',
        refreshToken: 'refresh',
        expiresIn: 900
      }));
      await login('user@test.com', 'password');
      
      // Mock error CON detail del backend
      global.fetch.mockResolvedValueOnce(mockError(400, 'El email ya está registrado.'));
      
      await expect(api.post('/usuarios', {})).rejects.toThrow('El email ya está registrado.');
    });
    
    it('login que requiere 2FA devuelve mensaje en español', async () => {
      global.fetch.mockResolvedValueOnce(mockResponse({
        requires2FA: true,
        totpSetup: { secret: 'ABC123', qrCodeUrl: 'otpauth://...', manualEntryKey: 'ABC123' }
      }));
      
      await expect(login('admin@test.com', 'password')).rejects.toMatchObject({
        requires2FA: true,
        message: 'Se requiere autenticación de dos factores'
      });
    });
  });
});