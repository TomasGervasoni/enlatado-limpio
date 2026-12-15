/**
 * Service Worker para Caja - PWA
 * 
 * ESTRATEGIA: Cache First para assets estáticos (JS, CSS, imágenes, manifest)
 * Network First para API calls (NO cacheamos respuestas de API - datos sensibles)
 * 
 * REFERENCIAS:
 * - Service Worker API: https://developer.mozilla.org/en-US/docs/Web/API/Service_Worker_API
 * - Workbox patterns (sin usar Workbox): https://developer.chrome.com/docs/workbox/
 * - PWA caching strategies: https://web.dev/articles/offline-cookbook
 */

const CACHE_NAME = 'caja-v1';
const ASSETS_TO_CACHE = [
  '/caja/',
  '/caja/index.html',
  '/caja/manifest.webmanifest',
  '/shared/theme.css',
  '/caja/caja.css',
  '/shared/assets/logo.svg'
  // Los JS chunks se agregan dinámicamente via install event
];

const API_PATH = '/api/v1/';

// Install: cachear assets estáticos
self.addEventListener('install', (event) => {
  event.waitUntil(
    caches.open(CACHE_NAME)
      .then((cache) => {
        console.log('[SW Caja] Cacheando assets estáticos');
        return cache.addAll(ASSETS_TO_CACHE);
      })
      .then(() => self.skipWaiting())
  );
});

// Activate: limpiar caches antiguos
self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches.keys()
      .then((cacheNames) => {
        return Promise.all(
          cacheNames
            .filter((name) => name !== CACHE_NAME)
            .map((name) => {
              console.log('[SW Caja] Eliminando cache antiguo:', name);
              return caches.delete(name);
            })
        );
      })
      .then(() => self.clients.claim())
  );
});

// Fetch: Cache First para assets, Network First para API
self.addEventListener('fetch', (event) => {
  const { request } = event;
  const url = new URL(request.url);
  
  // Solo manejar same-origin
  if (url.origin !== location.origin) {
    return;
  }
  
  // API calls: Network First, NO cachear (datos sensibles, frescura)
  if (url.pathname.startsWith(API_PATH)) {
    event.respondWith(networkFirstApi(request));
    return;
  }
  
  // Assets estáticos: Cache First
  if (request.method === 'GET' && isStaticAsset(url.pathname)) {
    event.respondWith(cacheFirst(request));
    return;
  }
  
  // Navegación (index.html): Network First con fallback a cache
  if (request.mode === 'navigate') {
    event.respondWith(networkFirstHtml(request));
    return;
  }
  
  // Resto: Network First
  event.respondWith(networkFirst(request));
});

/**
 * Cache First: sirve del cache, actualiza en background
 */
async function cacheFirst(request) {
  const cache = await caches.open(CACHE_NAME);
  const cached = await cache.match(request);
  
  if (cached) {
    // Actualizar en background (stale-while-revalidate)
    fetch(request).then((response) => {
      if (response.ok) cache.put(request, response.clone());
    }).catch(() => {});
    return cached;
  }
  
  try {
    const response = await fetch(request);
    if (response.ok) {
      cache.put(request, response.clone());
    }
    return response;
  } catch (error) {
    // Fallback offline page si existe
    const offline = await cache.match('/caja/offline.html');
    return offline || new Response('Sin conexión', { status: 503 });
  }
}

/**
 * Network First para HTML (navegación)
 */
async function networkFirstHtml(request) {
  const cache = await caches.open(CACHE_NAME);
  
  try {
    const response = await fetch(request);
    if (response.ok) {
      cache.put(request, response.clone());
    }
    return response;
  } catch (error) {
    const cached = await cache.match(request);
    if (cached) return cached;
    
    // Fallback a index.html para SPA routing
    const index = await cache.match('/caja/index.html');
    return index || new Response('Sin conexión', { status: 503 });
  }
}

/**
 * Network First para API (sin cache)
 */
async function networkFirstApi(request) {
  try {
    const response = await fetch(request);
    return response;
  } catch (error) {
    // Sin fallback offline para API - la app maneja errores
    return new Response(JSON.stringify({ 
      error: 'Sin conexión', 
      message: 'No se pudo conectar al servidor. Verificá tu conexión a internet.' 
    }), {
      status: 503,
      headers: { 'Content-Type': 'application/json' }
    });
  }
}

/**
 * Network First genérico
 */
async function networkFirst(request) {
  const cache = await caches.open(CACHE_NAME);
  
  try {
    const response = await fetch(request);
    if (response.ok) {
      cache.put(request, response.clone());
    }
    return response;
  } catch (error) {
    const cached = await cache.match(request);
    return cached || new Response('Sin conexión', { status: 503 });
  }
}

/**
 * Detecta si es un asset estático (JS, CSS, imágenes, fuentes, manifest)
 */
function isStaticAsset(pathname) {
  return /\.(js|css|png|jpg|jpeg|gif|svg|woff|woff2|ttf|eot|ico|webmanifest|json)$/i.test(pathname);
}

// Mensaje para skipWaiting desde la app
self.addEventListener('message', (event) => {
  if (event.data === 'SKIP_WAITING') {
    self.skipWaiting();
  }
});

console.log('[SW Caja] Service Worker cargado');