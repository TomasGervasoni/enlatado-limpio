/**
 * Configuración de Vite para multi-página (caja, dueño, tienda)
 * Cada app es una SPA independiente servida bajo /caja/, /dueno/, /tienda/
 * Build output: src/Api/wwwroot/ (servido por la API con UseStaticFiles)
 * https://vite.dev/config/
 */

import { defineConfig } from 'vite';
import { resolve } from 'node:path';

const apps = ['caja', 'dueno', 'tienda'];

export default defineConfig({
  root: '.',
  publicDir: 'public', // archivos estáticos que se copian tal cual (manifest, sw.js, icons)
  
  // Configuración multi-página: cada app tiene su entry point HTML y JS
  build: {
    outDir: '../Api/wwwroot', // GENERADO - se agrega al .gitignore
    emptyOutDir: true,
    manifest: true, // genera .vite/manifest.json para cache busting
    rollupOptions: {
      input: Object.fromEntries(
        apps.map(app => [app, resolve(__dirname, `${app}/index.html`)])
      ),
      // Cada app genera sus propios chunks (código compartido va a shared/)
      output: {
        entryFileNames: '[name]/assets/[name]-[hash].js',
        chunkFileNames: '[name]/assets/[name]-[hash].js',
        assetFileNames: '[name]/assets/[name]-[hash].[ext]',
        manualChunks: undefined // cada app es independiente
      }
    }
  },
  
  // Dev server: proxy a la API para /api/*
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: 'http://localhost:5000', // API en desarrollo
        changeOrigin: true
      }
    }
  },
  
  // Resolver alias para imports limpios
  resolve: {
    alias: {
      '@shared': resolve(__dirname, 'shared')
    }
  },
  
  // CSS: sin preprocesador, usamos CSS nativo con variables
  css: {
    devSourcemap: true
  },
  
  // ES modules nativos
  esbuild: {
    target: 'es2022'
  }
});