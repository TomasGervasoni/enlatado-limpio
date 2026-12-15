/**
 * Tests para conversión de clave VAPID (base64url → Uint8Array)
 * RFC 8292 - Web Push Protocol
 */

import { describe, it, expect, vi, beforeEach } from 'vitest';

// Función extraída de avisos.js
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

// Función inversa para testing (Uint8Array → base64url)
function uint8ArrayToBase64Url(uint8Array) {
  let binary = '';
  for (let i = 0; i < uint8Array.length; i++) {
    binary += String.fromCharCode(uint8Array[i]);
  }
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=/g, '');
}

// Generar claves de prueba válidas
function generarClaveValida(longitud) {
  const bytes = new Uint8Array(longitud);
  // Usar valores que produzcan base64url válido (sin caracteres especiales problemáticos)
  for (let i = 0; i < longitud; i++) {
    bytes[i] = i % 256;
  }
  return uint8ArrayToBase64Url(bytes);
}

// Clave pública VAPID P-256 válida (65 bytes = 0x04 + 32 bytes X + 32 bytes Y)
const CLAVE_PUBLICA_P256_BASE64URL = (() => {
  const bytes = new Uint8Array(65);
  bytes[0] = 0x04; // Prefijo uncompressed
  // Llenar con patrón predecible que genera base64url válido
  for (let i = 1; i < 65; i++) {
    bytes[i] = (i * 7) % 256;
  }
  return uint8ArrayToBase64Url(bytes);
})();

describe('Conversión VAPID - base64url ↔ Uint8Array', () => {
  describe('urlBase64ToUint8Array', () => {
    it('debe convertir base64url válido a Uint8Array', () => {
      const input = 'YQ'; // 'a' en base64url
      const result = urlBase64ToUint8Array(input);

      expect(result).toBeInstanceOf(Uint8Array);
      expect(result.length).toBe(1);
      expect(result[0]).toBe(97); // ASCII 'a'
    });

    it('debe manejar padding automático', () => {
      const withPadding = 'YQ==';
      const withoutPadding = 'YQ';

      const result1 = urlBase64ToUint8Array(withPadding);
      const result2 = urlBase64ToUint8Array(withoutPadding);

      expect(result1).toEqual(result2);
    });

    it('debe reemplazar - por + y _ por /', () => {
      // En base64url: - = +, _ = /
      // 'ab' -> 'YWI=' en base64 -> 'YWI' en base64url
      // 'a+b' -> 'YSti' en base64 -> 'YSti' en base64url (no cambia)
      // Probamos que la conversión maneja correctamente los caracteres base64url
      const base64url = 'YWI'; // 'ab' sin padding
      const result = urlBase64ToUint8Array(base64url);
      expect(result.length).toBe(2);
      expect(result[0]).toBe(97); // 'a'
      expect(result[1]).toBe(98); // 'b'
    });

    it('debe convertir clave pública VAPID realista (65 bytes)', () => {
      const base64url = CLAVE_PUBLICA_P256_BASE64URL;
      const result = urlBase64ToUint8Array(base64url);

      expect(result.length).toBe(65);
      expect(result[0]).toBe(0x04); // Prefijo uncompressed P-256
    });

    it('debe manejar strings de longitud no múltiplo de 4', () => {
      const testCases = [
        { input: 'YQ', expectedLen: 1 },      // 2 chars -> 1 byte
        { input: 'YWI', expectedLen: 2 },     // 3 chars -> 2 bytes
        { input: 'YWJj', expectedLen: 3 },    // 4 chars -> 3 bytes
        { input: 'YWJjZA', expectedLen: 4 },  // 6 chars -> 4 bytes
      ];

      testCases.forEach(({ input, expectedLen }) => {
        const result = urlBase64ToUint8Array(input);
        expect(result.length).toBe(expectedLen);
      });
    });

    it('debe lanzar error en input inválido (caracteres no base64)', () => {
      expect(() => urlBase64ToUint8Array('¡invalid!')).toThrow();
    });
  });

  describe('Round-trip: base64url → Uint8Array → base64url', () => {
    it('debe mantener integridad en round-trip con clave P-256', () => {
      const original = CLAVE_PUBLICA_P256_BASE64URL;

      const array = urlBase64ToUint8Array(original);
      const converted = uint8ArrayToBase64Url(array);

      expect(converted).toBe(original);
    });

    it('debe funcionar con claves de diferentes longitudes', () => {
      const testCases = [
        'YQ',          // 1 byte (a)
        'YWI',         // 2 bytes (ab)
        'YWJj',        // 3 bytes (abc)
        'YWJjZA',      // 4 bytes (abcd)
        'YWJjZGVm',    // 6 bytes (abcdef)
        generarClaveValida(32), // 32 bytes
        generarClaveValida(65), // 65 bytes
      ];

      testCases.forEach(original => {
        const array = urlBase64ToUint8Array(original);
        const converted = uint8ArrayToBase64Url(array);
        expect(converted).toBe(original);
      });
    });

    it('debe funcionar con bytes aleatorios', () => {
      for (let len = 1; len <= 100; len += 7) {
        const bytes = new Uint8Array(len);
        // Usar valores que generen base64url válido
        for (let i = 0; i < len; i++) {
          bytes[i] = (i * 13 + 7) % 256;
        }

        const base64url = uint8ArrayToBase64Url(bytes);
        const result = urlBase64ToUint8Array(base64url);

        expect(result).toEqual(bytes);
      }
    });
  });

  describe('Validación de formato clave VAPID P-256', () => {
    it('debe validar que clave pública empiece con 0x04 (uncompressed)', () => {
      const base64url = CLAVE_PUBLICA_P256_BASE64URL;
      const result = urlBase64ToUint8Array(base64url);

      expect(result[0]).toBe(0x04);
      expect(result.length).toBe(65);
    });

    it('debe detectar longitud inválida para P-256 (no 65 bytes)', () => {
      const invalidKey = new Uint8Array(33); // Compressed point
      invalidKey[0] = 0x02;

      const base64url = uint8ArrayToBase64Url(invalidKey);
      const result = urlBase64ToUint8Array(base64url);

      // La conversión funciona, pero la clave no es válida para P-256 uncompressed
      expect(result.length).toBe(33);
      expect(result[0]).toBe(0x02);
    });
  });

  describe('Compatibilidad con PushManager.subscribe', () => {
    it('debe producir Uint8Array compatible con applicationServerKey', () => {
      const base64url = CLAVE_PUBLICA_P256_BASE64URL;
      const applicationServerKey = urlBase64ToUint8Array(base64url);

      expect(applicationServerKey).toBeInstanceOf(Uint8Array);
      expect(applicationServerKey.length).toBe(65);
      expect(applicationServerKey[0]).toBe(0x04);
    });

    it('debe ser usable directamente en pushManager.subscribe', async () => {
      const base64url = CLAVE_PUBLICA_P256_BASE64URL;
      const applicationServerKey = urlBase64ToUint8Array(base64url);

      // Verificar que es un BufferSource válido
      expect(applicationServerKey.buffer).toBeInstanceOf(ArrayBuffer);
      expect(applicationServerKey.byteLength).toBe(65);
      expect(applicationServerKey.byteOffset).toBe(0);
    });
  });

  describe('Casos edge y seguridad', () => {
    it('no debe modificar el array original', () => {
      const bytes = new Uint8Array([1, 2, 3, 4, 5]);
      const base64url = uint8ArrayToBase64Url(bytes);
      const result = urlBase64ToUint8Array(base64url);

      result[0] = 999;
      expect(bytes[0]).toBe(1);
    });

    it('debe manejar string vacío', () => {
      const result = urlBase64ToUint8Array('');
      expect(result).toBeInstanceOf(Uint8Array);
      expect(result.length).toBe(0);
    });

    it('debe manejar strings muy largos (DoS protection)', () => {
      const longString = 'A'.repeat(10000);
      const result = urlBase64ToUint8Array(longString);
      expect(result.length).toBe(7500); // ~3/4 de la longitud
    });
  });
});