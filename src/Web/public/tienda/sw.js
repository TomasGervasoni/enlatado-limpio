/**
 * Service Worker para Tienda - PWA
 * Cache First para assets, Network First para API (sin cachear datos sensibles)
 */

const CACHE_NAME = 'tienda-v1';
const ASSETS_TO_CACHE = [
  '/tienda/',
  '/tienda/index.html',
  '/tienda/manifest.webmanifest',
  '/shared/theme.css',
  '/tienda/tienda.css',
  '/shared/assets/logo.svg'
];

const API_PATH = '/api/v1/';

self.addEventListener('install', (event) => {
  event.waitUntil(
    caches.open(CACHE_NAME)
      .then((cache) => cache.addAll(ASSETS_TO_CACHE))
      .then(() => self.skipWaiting())
  );
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches.keys()
      .then((cacheNames) => Promise.all(
        cacheNames
          .filter((name) => name !== CACHE_NAME)
          .map((name) => caches.delete(name))
      ))
      .then(() => self.clients.claim())
  );
});

self.addEventListener('fetch', (event) => {
  const { request } = event;
  const url = new URL(request.url);
  
  if (url.origin !== location.origin) return;
  
  if (url.pathname.startsWith(API_PATH)) {
    event.respondWith(networkFirstApi(request));
    return;
  }
  
  if (request.method === 'GET' && isStaticAsset(url.pathname)) {
    event.respondWith(cacheFirst(request));
    return;
  }
  
  if (request.mode === 'navigate') {
    event.respondWith(networkFirstHtml(request));
    return;
  }
  
  event.respondWith(networkFirst(request));
});

async function cacheFirst(request) {
  const cache = await caches.open(CACHE_NAME);
  const cached = await cache.match(request);
  
  if (cached) {
    fetch(request).then((r) => r.ok && cache.put(request, r.clone())).catch(() => {});
    return cached;
  }
  
  try {
    const response = await fetch(request);
    if (response.ok) cache.put(request, response.clone());
    return response;
  } catch {
    const offline = await cache.match('/tienda/offline.html');
    return offline || new Response('Sin conexión', { status: 503 });
  }
}

async function networkFirstHtml(request) {
  const cache = await caches.open(CACHE_NAME);
  
  try {
    const response = await fetch(request);
    if (response.ok) cache.put(request, response.clone());
    return response;
  } catch {
    const cached = await cache.match(request);
    if (cached) return cached;
    const index = await cache.match('/tienda/index.html');
    return index || new Response('Sin conexión', { status: 503 });
  }
}

async function networkFirstApi(request) {
  try {
    return await fetch(request);
  } catch {
    return new Response(JSON.stringify({ 
      error: 'Sin conexión', 
      message: 'No se pudo conectar al servidor.' 
    }), { status: 503, headers: { 'Content-Type': 'application/json' } });
  }
}

async function networkFirst(request) {
  const cache = await caches.open(CACHE_NAME);
  
  try {
    const response = await fetch(request);
    if (response.ok) cache.put(request, response.clone());
    return response;
  } catch {
    const cached = await cache.match(request);
    return cached || new Response('Sin conexión', { status: 503 });
  }
}

function isStaticAsset(pathname) {
  return /\.(js|css|png|jpg|jpeg|gif|svg|woff|woff2|ttf|eot|ico|webmanifest|json)$/i.test(pathname);
}

self.addEventListener('message', (event) => {
  if (event.data === 'SKIP_WAITING') self.skipWaiting();
});

console.log('[SW Tienda] Service Worker cargado');