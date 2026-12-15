/**
 * Módulos apagados (Modulos:Desactivados en el servidor): su pantalla no se muestra ni se puede abrir.
 * Todas las pantallas (tienda, caja, panel del dueño) usan este archivo.
 */

// Ruta del panel del dueño -> módulo del servidor que la sostiene
export const MODULO_DE_RUTA = {
  '#/escanear': 'Scan',
  '#/ingreso': 'Compras',
  '#/importar': 'Productos',
  '#/conteo': 'Productos',
  '#/productos': 'Productos',
  '#/reportes': 'Reportes',
  '#/avisos': 'Notificaciones',
};

// Botones que llevan a otra pantalla sin ser un link (id -> módulo de destino)
export const BOTON_A_MODULO = {
  agregarIngresoBtn: 'Compras',
  verProductosBtn: 'Productos',
  verHistorialBtn: 'Productos',
};

let apagados = [];

export function setModulosApagados(lista) {
  apagados = (lista || []).map(m => String(m).toLowerCase());
}

export function moduloActivo(nombre) {
  return !nombre || !apagados.includes(String(nombre).toLowerCase());
}

export function rutaPermitida(hash) {
  return moduloActivo(MODULO_DE_RUTA[hash]);
}

export async function cargarModulosApagados() {
  try {
    const r = await fetch('/api/v1/modulos', { signal: AbortSignal.timeout(3000) });
    setModulosApagados(r.ok ? (await r.json()).desactivados : []);
  } catch {
    setModulosApagados([]);
  }
  globalThis.__modulosOff = apagados;
  return apagados;
}

/** Quita de la pantalla todo link o botón que lleve a un módulo apagado. */
export function ocultarAccesosApagados(root) {
  if (!root) return;
  for (const [ruta, modulo] of Object.entries(MODULO_DE_RUTA)) {
    if (moduloActivo(modulo)) continue;
    root.querySelectorAll(`a[href="${ruta}"], [data-ruta="${ruta}"]`).forEach(el => el.remove());
  }
  for (const [id, modulo] of Object.entries(BOTON_A_MODULO)) {
    if (moduloActivo(modulo)) continue;
    root.querySelectorAll(`#${id}`).forEach(el => el.remove());
  }
}

/** Pantalla completa de aviso cuando todo el sitio depende de un módulo apagado. */
export function mostrarNoDisponible(root, texto = 'Esta función no está disponible en este sistema.') {
  root.innerHTML = `<div class="error-screen" role="status"><h2>No disponible</h2><p>${texto}</p></div>`;
}
