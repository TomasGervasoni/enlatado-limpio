/**
 * Configuración de Vitest para tests del frontend
 * https://vitest.dev/config/
 */

import { defineConfig } from 'vitest/config';
import { resolve } from 'node:path';

export default defineConfig({
  test: {
    environment: 'jsdom',
    globals: true,
    include: ['**/*.test.js'],
    coverage: {
      provider: 'v8',
      reporter: ['text', 'json', 'html'],
      reportsDirectory: '../../tests/Ecommerce.Tests/Coverage/Frontend',
      exclude: ['**/node_modules/**', '**/*.test.js', '**/vitest.config.js']
    },
    // Setup files para globals, mocks, etc.
    setupFiles: ['./vitest.setup.js'],
    // Timeout para tests async
    testTimeout: 10000,
    // Pool para paralelismo
    pool: 'threads',
    poolOptions: {
      threads: {
        singleThread: false
      }
    }
  },
  
  resolve: {
    alias: {
      '@shared': resolve(__dirname, 'shared')
    }
  }
});