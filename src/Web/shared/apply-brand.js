/**
 * apply-brand.js — Aplica la configuración de marca.json a variables CSS en :root
 * 
 * FLUJO:
 * 1. Se ejecuta al cargar la página (importado en cada entry point de las apps)
 * 2. Fetch marca.json (misma carpeta shared/)
 * 3. Mapea cada propiedad del JSON a su variable CSS correspondiente
 * 4. Setea en document.documentElement.style.setProperty('--variable', valor)
 * 5. Dispara evento 'brand:applied' para que otros scripts sepan que ya pueden usar las variables
 * 
 * SEGURIDAD: Solo lee JSON estático del mismo origen. No hay innerHTML ni eval.
 * 
 * REFERENCIAS:
 * - CSSStyleDeclaration.setProperty: https://developer.mozilla.org/en-US/docs/Web/API/CSSStyleDeclaration/setProperty
 * - Fetch API: https://developer.mozilla.org/en-US/docs/Web/API/Fetch_API
 */

// Mapeo de claves de marca.json -> variables CSS en :root
export const BRAND_TO_CSS_MAP = {
  // Colores
  'colores.primario': '--color-primario',
  'colores.primarioHover': '--color-primario-hover',
  'colores.primarioClaro': '--color-primario-claro',
  'colores.secundario': '--color-secundario',
  'colores.secundarioHover': '--color-secundario-hover',
  'colores.fondo': '--color-fondo',
  'colores.fondoAlt': '--color-fondo-alt',
  'colores.texto': '--color-texto',
  'colores.textoMuted': '--color-texto-muted',
  'colores.borde': '--color-borde',
  'colores.exito': '--color-exito',
  'colores.exitoFondo': '--color-exito-fondo',
  'colores.advertencia': '--color-advertencia',
  'colores.advertenciaFondo': '--color-advertencia-fondo',
  'colores.error': '--color-error',
  'colores.errorFondo': '--color-error-fondo',
  
  // Fuente
  'fuente.familia': '--fuente-familia',
  'fuente.tamanoBase': '--fuente-tamano-base',
  'fuente.tamanoPequeño': '--fuente-tamano-pequeno',
  'fuente.tamanoGrande': '--fuente-tamano-grande',
  
  // Espaciado
  'espaciado.base': '--espacio-base',
  'espaciado.xs': '--espacio-xs',
  'espaciado.sm': '--espacio-sm',
  'espaciado.md': '--espacio-md',
  'espaciado.lg': '--espacio-lg',
  'espaciado.xl': '--espacio-xl',
  'espaciado.xxl': '--espacio-xxl',
  
  // Radio
  'radio.sm': '--radio-sm',
  'radio.md': '--radio-md',
  'radio.lg': '--radio-lg',
  'radio.full': '--radio-full',
  
  // Sombra
  'sombra.sm': '--sombra-sm',
  'sombra.md': '--sombra-md',
  'sombra.lg': '--sombra-lg',
  
  // Transición
  'transicion.rapida': '--transicion-rapida',
  'transicion.normal': '--transicion-normal',
  'transicion.lenta': '--transicion-lenta',
  
  // Breakpoints
  'breakpoints.movil': '--bp-movil',
  'breakpoints.tablet': '--bp-tablet',
  'breakpoints.desktop': '--bp-desktop'
};

/**
 * Obtiene un valor anidado de un objeto usando notación de punto (ej: 'colores.primario')
 */
function getNested(obj, path) {
  return path.split('.').reduce((acc, key) => acc?.[key], obj);
}

/**
 * Aplica la marca al DOM
 * @param {Object} marca - Objeto parseado de marca.json
 */
export function applyBrand(marca) {
  const root = document.documentElement;
  let applied = 0;
  
  for (const [jsonPath, cssVar] of Object.entries(BRAND_TO_CSS_MAP)) {
    const value = getNested(marca, jsonPath);
    if (value !== undefined && value !== null) {
      // Las variables CSS aceptan strings. Nos aseguramos de que sea string.
      root.style.setProperty(cssVar, String(value));
      applied++;
    }
  }
  
  // Logo: actualizamos el <img> del header si existe (selector genérico)
  if (marca.logo?.svg) {
    const logoImg = document.querySelector('[data-brand-logo]');
    if (logoImg) {
      logoImg.src = marca.logo.svg;
      logoImg.alt = marca.logo.alt || marca.nombre;
    }
  }
  
  // Nombre de la app en title y meta
  if (marca.nombre) {
    document.title = marca.nombre;
    const metaAppName = document.querySelector('meta[name="application-name"]');
    if (metaAppName) metaAppName.content = marca.nombre;
  }
  
  // Disparamos evento para que otros módulos sepan que la marca está lista
  document.dispatchEvent(new CustomEvent('brand:applied', { detail: { marca, applied } }));
  
  return { applied };
}

/**
 * Carga marca.json y la aplica. Se auto-ejecuta al importar.
 * En desarrollo (Vite) marca.json se sirve como archivo estático desde /shared/
 * En producción (build) Vite lo copia a la carpeta de assets y la ruta cambia.
 * Usamos import.meta.url para resolver la ruta relativa a este módulo.
 */
export async function loadAndApplyBrand() {
  try {
    // En Vite, import.meta.url apunta al archivo JS actual.
    // Calculamos la ruta a marca.json (misma carpeta shared/)
    const baseUrl = new URL('.', import.meta.url).href;
    const response = await fetch(`${baseUrl}marca.json`, { cache: 'no-cache' });
    
    if (!response.ok) {
      throw new Error(`No se pudo cargar marca.json: ${response.status}`);
    }
    
    const marca = await response.json();
    return applyBrand(marca);
  } catch (error) {
    console.error('[apply-brand] Error cargando marca:', error);
    // No rompemos la app: las variables CSS por defecto en theme.css sirven como fallback
    document.dispatchEvent(new CustomEvent('brand:error', { detail: { error } }));
    return { applied: 0, error };
  }
}

// Auto-ejecución al importar este módulo
loadAndApplyBrand();

/**
 * Helper para escuchar cuando la marca está lista (útil en otros módulos)
 * @param {Function} callback - Recibe { marca, applied }
 * @returns {Function} cleanup para remover el listener
 */
export function onBrandReady(callback) {
  const handler = (e) => callback(e.detail);
  document.addEventListener('brand:applied', handler);
  return () => document.removeEventListener('brand:applied', handler);
}