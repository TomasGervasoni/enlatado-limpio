/**
 * Setup global para Vitest tests
 * Se ejecuta antes de cada archivo de test
 */

import { vi } from 'vitest';

// Mock fetch global si no existe
if (typeof global.fetch === 'undefined') {
  global.fetch = vi.fn();
}

// Mock ResizeObserver (usado por algunos componentes)
global.ResizeObserver = vi.fn().mockImplementation(() => ({
  observe: vi.fn(),
  unobserve: vi.fn(),
  disconnect: vi.fn()
}));

// Mock matchMedia
Object.defineProperty(window, 'matchMedia', {
  writable: true,
  value: vi.fn().mockImplementation(query => ({
    matches: false,
    media: query,
    onchange: null,
    addListener: vi.fn(),
    removeListener: vi.fn(),
    addEventListener: vi.fn(),
    removeEventListener: vi.fn(),
    dispatchEvent: vi.fn()
  }))
});

// Mock IntersectionObserver
global.IntersectionObserver = vi.fn().mockImplementation(() => ({
  observe: vi.fn(),
  unobserve: vi.fn(),
  disconnect: vi.fn()
}));

// Mock localStorage
const localStorageMock = {
  getItem: vi.fn(),
  setItem: vi.fn(),
  removeItem: vi.fn(),
  clear: vi.fn()
};
Object.defineProperty(window, 'localStorage', { value: localStorageMock });

// Mock sessionStorage
const sessionStorageMock = {
  getItem: vi.fn(),
  setItem: vi.fn(),
  removeItem: vi.fn(),
  clear: vi.fn()
};
Object.defineProperty(window, 'sessionStorage', { value: sessionStorageMock });

// Mock navigator.clipboard
Object.defineProperty(navigator, 'clipboard', {
  value: {
    writeText: vi.fn().mockResolvedValue(undefined),
    readText: vi.fn().mockResolvedValue('')
  }
});

// Limpiar todos los mocks antes de cada test
beforeEach(() => {
  vi.clearAllMocks();
  // Reset document
  document.documentElement.style.cssText = '';
  document.title = '';
  document.body.innerHTML = '';
  // Reset meta tags
  const metas = document.head.querySelectorAll('meta');
  metas.forEach(m => m.remove());
});

// Silenciar console.error en tests (opcional, útil para testear errores)
const originalError = console.error;
beforeAll(() => {
  console.error = (...args) => {
    if (args[0]?.includes?.('act(...):') || args[0]?.includes?.('Warning:')) {
      return; // Ignorar warnings de React/act si aparecieran
    }
    originalError.call(console, ...args);
  };
});

afterAll(() => {
  console.error = originalError;
});