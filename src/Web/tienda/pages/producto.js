/**
 * producto.js — Página de detalle de producto
 * Selector de talle/color SOLO para variantes con stock > 0
 * Variantes sin stock: deshabilitadas y marcadas "Sin stock"
 * Producto sin stock (sin variantes o todas sin stock): cartel "Sin stock"
 */

import { catalogoApi } from '../api.js';
import { cart } from '../cart.js';
import { toast } from '../toast.js';
import { navigate, getCurrentRoute, onRouteChange } from '../router.js';
import { formatPrice } from '../cart.js';

/**
 * Renderiza la página de detalle de producto
 * @returns {HTMLElement}
 */
export function createProductoPage() {
  const section = document.createElement('section');
  section.className = 'producto-page';
  section.setAttribute('aria-label', 'Detalle de producto');
  
  section.innerHTML = `
    <div class="producto-cargando" hidden>
      <div class="spinner" aria-hidden="true"></div>
      <p>Cargando producto...</p>
    </div>
    <div class="producto-error" hidden>
      <p>No se pudo cargar el producto</p>
      <button class="btn btn-secondary" data-action="retry">Reintentar</button>
      <a href="#/" class="btn btn-ghost" data-action="volver">Volver al catálogo</a>
    </div>
    <article class="producto-detalle" hidden></article>
  `;
  
  const loading = section.querySelector('.producto-cargando');
  const error = section.querySelector('.producto-error');
  const detalle = section.querySelector('.producto-detalle');
  
  error.querySelector('[data-action="retry"]').addEventListener('click', loadProducto);
  error.querySelector('[data-action="volver"]').addEventListener('click', () => navigate('/'));
  
  // Cargar producto al montar
  loadProducto();
  
  // Escuchar cambios de ruta (por si cambia el ID sin recargar)
  const unsubscribe = onRouteChange(({ params }) => {
    if (params.id) {
      loadProducto(params.id);
    }
  });
  
  // Cleanup al desmontar
  section._cleanup = () => unsubscribe();
  
  return section;
  
  async function loadProducto(idFromParams) {
    const { params } = getCurrentRoute();
    const id = idFromParams || params.id;
    
    if (!id) {
      showError('ID de producto inválido');
      return;
    }
    
    loading.hidden = false;
    error.hidden = true;
    detalle.hidden = true;
    detalle.innerHTML = '';
    
    try {
      const producto = await catalogoApi.detalle(parseInt(id, 10));
      renderProducto(producto, detalle);
      loading.hidden = true;
      detalle.hidden = false;
    } catch (err) {
      console.error('Error cargando producto:', err);
      showError(err.message || 'No se pudo cargar el producto');
    }
  }
  
  function showError(message) {
    loading.hidden = true;
    detalle.hidden = true;
    error.hidden = false;
    error.querySelector('p').textContent = message;
  }
}

/**
 * Renderiza el detalle del producto
 */
function renderProducto(prod, container) {
  const tieneVariantes = prod.TieneVariantes;
  const variantes = prod.Variantes || [];
  
  // Filtrar variantes activas y separar con/sin stock
  const variantesConStock = variantes.filter(v => v.StockActual > 0);
  const variantesSinStock = variantes.filter(v => v.StockActual === 0);
  const hayStockGlobal = !tieneVariantes ? (prod.StockActual > 0) : (variantesConStock.length > 0);
  
  // Agrupar por talle y color para selector tipo grilla
  const talles = [...new Set(variantesConStock.map(v => v.Talle).filter(Boolean))].sort();
  const colores = [...new Set(variantesConStock.map(v => v.Color).filter(Boolean))].sort();
  
  let selectedVariante = null;
  // La página /compartir/producto/:id lleva la foto del producto en Open Graph (vista previa en WhatsApp y redes).
  const shareUrl = `${window.location.origin}/compartir/producto/${prod.Id}`;
  
  container.innerHTML = `
    <div class="producto-gallery">
      ${prod.ImagenUrl ? `
        <img src="${escapeHtml(prod.ImagenUrl)}" alt="${escapeHtml(prod.Nombre)}" class="producto-imagen-principal">
      ` : `
        <div class="producto-imagen-principal placeholder" aria-hidden="true"><span>📦</span></div>
      `}
    </div>
    <div class="producto-info">
      <h1 class="producto-titulo">${escapeHtml(prod.Nombre)}</h1>
      ${prod.Codigo ? `<p class="producto-sku">SKU: ${escapeHtml(prod.Codigo)}</p>` : ''}
      ${prod.Descripcion ? `<p class="producto-descripcion">${escapeHtml(prod.Descripcion)}</p>` : ''}
      <p class="producto-precio" aria-label="Precio">${formatPrice(prod.PrecioLista)}</p>
      <div class="producto-compartir" aria-label="Compartir este producto">
        <span>Compartir:</span>
        <a href="https://wa.me/?text=${encodeURIComponent(prod.Nombre + ' ' + shareUrl)}" target="_blank" rel="noopener noreferrer" data-compartir="whatsapp">WhatsApp</a>
        <a href="https://www.facebook.com/sharer/sharer.php?u=${encodeURIComponent(shareUrl)}" target="_blank" rel="noopener noreferrer" data-compartir="facebook">Facebook</a>
        <a href="https://twitter.com/intent/tweet?url=${encodeURIComponent(shareUrl)}&text=${encodeURIComponent(prod.Nombre)}" target="_blank" rel="noopener noreferrer" data-compartir="x">X</a>
        <button type="button" class="btn btn-ghost btn-sm" data-compartir="copiar">Copiar enlace</button>
      </div>
      
      ${!hayStockGlobal ? `
        <div class="producto-sin-stock-alerta" role="alert">
          <span class="sin-stock-icon" aria-hidden="true">📦</span>
          <strong>Sin stock</strong>
          <p>Este producto no tiene stock disponible en este momento.</p>
        </div>
      ` : ''}
      
      ${tieneVariantes && hayStockGlobal ? renderSelectorVariantes(variantesConStock, variantesSinStock, talles, colores) : ''}
      
      <div class="producto-acciones">
        <label class="cantidad-selector">
          <span class="visually-hidden">Cantidad</span>
          <button type="button" class="btn-cantidad btn-restar" aria-label="Restar cantidad" disabled>−</button>
          <input type="number" class="cantidad-input" value="1" min="1" max="99" aria-label="Cantidad" readonly>
          <button type="button" class="btn-cantidad btn-sumar" aria-label="Sumar cantidad">+</button>
        </label>
        <button class="btn btn-primary btn-agregar-carrito btn-block" 
                ${!hayStockGlobal ? 'disabled' : ''}
                aria-label="${hayStockGlobal ? `Agregar ${escapeHtml(prod.Nombre)} al carrito` : 'Producto sin stock'}">
          ${hayStockGlobal ? 'Agregar al carrito' : 'Sin stock'}
        </button>
      </div>
      
      <p class="producto-nota" hidden>
        <span aria-hidden="true">ℹ️</span>
        El stock se reserva por 15 minutos mientras completás el pago.
      </p>
    </div>
  `;

  container.querySelector('[data-compartir="copiar"]')?.addEventListener('click', async (ev) => {
    try {
      if (navigator.share) await navigator.share({ title: prod.Nombre, url: shareUrl });
      else await navigator.clipboard.writeText(shareUrl);
      ev.currentTarget.textContent = '¡Listo!';
    } catch { /* el usuario canceló */ }
  });
  
  // Referencias a elementos
  const cantidadInput = container.querySelector('.cantidad-input');
  const btnRestar = container.querySelector('.btn-restar');
  const btnSumar = container.querySelector('.btn-sumar');
  const btnAgregar = container.querySelector('.btn-agregar-carrito');
  const notaReserva = container.querySelector('.producto-nota');
  
  // Selector de variantes (grilla talle x color)
  const selectorGrid = container.querySelector('.variantes-grid');
  if (selectorGrid) {
    selectorGrid.addEventListener('click', (e) => {
      const btn = e.target.closest('.variante-btn');
      if (!btn || btn.disabled) return;
      
      // Deseleccionar anterior
      selectorGrid.querySelectorAll('.variante-btn.selected').forEach(b => b.classList.remove('selected'));
      btn.classList.add('selected');
      
      selectedVariante = {
        id: parseInt(btn.dataset.varianteId, 10),
        sku: btn.dataset.sku,
        nombre: btn.dataset.nombre,
        talle: btn.dataset.talle,
        color: btn.dataset.color,
        precioExtra: parseFloat(btn.dataset.precioExtra),
        stock: parseInt(btn.dataset.stock, 10)
      };
      
      updatePrecio(prod.PrecioLista, selectedVariante.precioExtra);
      updateStockInfo(selectedVariante.stock);
      btnAgregar.disabled = false;
      btnAgregar.textContent = 'Agregar al carrito';
      notaReserva.hidden = false;
    });
  }
  
  // Contador de cantidad
  btnRestar.addEventListener('click', () => {
    const val = parseInt(cantidadInput.value, 10);
    if (val > 1) {
      cantidadInput.value = val - 1;
      updateButtons();
    }
  });
  
  btnSumar.addEventListener('click', () => {
    const maxStock = selectedVariante?.stock || (tieneVariantes ? 99 : prod.StockActual);
    const val = parseInt(cantidadInput.value, 10);
    if (val < maxStock && val < 99) {
      cantidadInput.value = val + 1;
      updateButtons();
    }
  });
  
  cantidadInput.addEventListener('change', () => {
    let val = parseInt(cantidadInput.value, 10) || 1;
    const maxStock = selectedVariante?.stock || (tieneVariantes ? 99 : prod.StockActual);
    val = Math.max(1, Math.min(val, maxStock, 99));
    cantidadInput.value = val;
    updateButtons();
  });
  
  function updateButtons() {
    const val = parseInt(cantidadInput.value, 10);
    const maxStock = selectedVariante?.stock || (tieneVariantes ? 99 : prod.StockActual);
    btnRestar.disabled = val <= 1;
    btnSumar.disabled = val >= maxStock || val >= 99;
  }
  
  // Agregar al carrito
  btnAgregar.addEventListener('click', () => {
    if (!hayStockGlobal) return;
    
    const cantidad = parseInt(cantidadInput.value, 10);
    const precioFinal = prod.PrecioLista + (selectedVariante?.precioExtra || 0);
    
    const item = {
      productoId: prod.Id,
      varianteId: selectedVariante?.id || null,
      cantidad,
      precioUnitario: precioFinal,
      productoNombre: prod.Nombre,
      varianteNombre: selectedVariante?.nombre || null,
      imagenUrl: prod.ImagenUrl || null
    };
    
    cart.add(item);
    toast.success(`${prod.Nombre} agregado al carrito`);
    
    // Feedback visual
    btnAgregar.textContent = '¡Agregado!';
    btnAgregar.classList.add('added');
    setTimeout(() => {
      btnAgregar.textContent = 'Agregar al carrito';
      btnAgregar.classList.remove('added');
    }, 1500);
  });
  
  function updatePrecio(base, extra) {
    const precioEl = container.querySelector('.producto-precio');
    const total = base + (extra || 0);
    precioEl.textContent = formatPrice(total);
    if (extra > 0) {
      precioEl.innerHTML += ` <small>(+${formatPrice(extra)} por variante)</small>`;
    }
  }
  
  function updateStockInfo(stock) {
    let stockEl = container.querySelector('.stock-seleccionado');
    if (!stockEl) {
      stockEl = document.createElement('p');
      stockEl.className = 'stock-seleccionado';
      container.querySelector('.producto-acciones').prepend(stockEl);
    }
    stockEl.innerHTML = `<span aria-hidden="true">📦</span> Stock disponible: <strong>${stock}</strong> unidad${stock !== 1 ? 'es' : ''}`;
  }
}

/**
 * Renderiza selector de variantes (grilla Talle × Color)
 */
function renderSelectorVariantes(variantesConStock, variantesSinStock, talles, colores) {
  // Si hay ambos talles y colores → grilla
  // Si solo hay talles O solo colores → lista simple
  const esGrilla = talles.length > 0 && colores.length > 0;
  
  if (esGrilla) {
    return `
      <fieldset class="variantes-selector">
        <legend>Elegí talle y color</legend>
        <div class="variantes-grid" role="radiogroup" aria-label="Variantes disponibles">
          ${renderGrillaVariantes(talles, colores, variantesConStock, variantesSinStock)}
        </div>
        ${variantesSinStock.length > 0 ? `
          <p class="variantes-sin-stock-nota">
            <span aria-hidden="true">ℹ️</span>
            Las combinaciones tachadas no tienen stock disponible.
          </p>
        ` : ''}
      </fieldset>
    `;
  } else {
    // Lista simple (solo talles O solo colores)
    const items = [...variantesConStock, ...variantesSinStock];
    return `
      <fieldset class="variantes-selector">
        <legend>Elegí ${talles.length > 0 ? 'talle' : 'color'}</legend>
        <div class="variantes-lista" role="radiogroup" aria-label="Variantes disponibles">
          ${items.map(v => renderVarianteButton(v, v.StockActual > 0)).join('')}
        </div>
      </fieldset>
    `;
  }
}

/**
 * Renderiza grilla Talle × Color
 */
function renderGrillaVariantes(talles, colores, conStock, sinStock) {
  const allVariantes = [...conStock, ...sinStock];
  const varianteMap = new Map(allVariantes.map(v => [`${v.Talle}|${v.Color}`, v]));
  
  let html = '<div class="variantes-grid-header"><span class="esquina"></span>';
  for (const color of colores) {
    html += `<span class="color-header">${escapeHtml(color)}</span>`;
  }
  html += '</div>';
  
  for (const talle of talles) {
    html += `<div class="variantes-grid-row"><span class="talle-header">${escapeHtml(talle)}</span>`;
    for (const color of colores) {
      const key = `${talle}|${color}`;
      const variante = varianteMap.get(key);
      const hayStock = variante && variante.StockActual > 0;
      html += `<button type="button" 
        class="variante-btn ${hayStock ? '' : 'sin-stock'}" 
        role="radio" 
        aria-checked="false"
        aria-label="${variante ? `${variante.Nombre} - ${hayStock ? 'disponible' : 'sin stock'}` : 'No disponible'}"
        ${hayStock ? '' : 'disabled'}
        ${variante ? `data-variante-id="${variante.Id}" data-sku="${escapeHtml(variante.Sku)}" data-nombre="${escapeHtml(variante.Nombre)}" data-talle="${escapeHtml(variante.Talle)}" data-color="${escapeHtml(variante.Color)}" data-precio-extra="${variante.PrecioExtra}" data-stock="${variante.StockActual}"` : ''}>
        ${hayStock ? '' : '<span class="tachado" aria-hidden="true"></span>'}
      </button>`;
    }
    html += '</div>';
  }
  return html;
}

/**
 * Renderiza botón de variante para lista simple
 */
function renderVarianteButton(variante, hayStock) {
  return `<button type="button" 
    class="variante-btn ${hayStock ? '' : 'sin-stock'}" 
    role="radio" 
    aria-checked="false"
    aria-label="${variante.Nombre} - ${hayStock ? 'disponible' : 'sin stock'}"
    ${hayStock ? '' : 'disabled'}
    data-variante-id="${variante.Id}" 
    data-sku="${escapeHtml(variante.Sku)}" 
    data-nombre="${escapeHtml(variante.Nombre)}" 
    data-talle="${escapeHtml(variante.Talle || '')}" 
    data-color="${escapeHtml(variante.Color || '')}" 
    data-precio-extra="${variante.PrecioExtra}" 
    data-stock="${variante.StockActual}">
    ${hayStock ? escapeHtml(variante.Nombre) : `<span class="tachado" aria-hidden="true"></span>${escapeHtml(variante.Nombre)}`}
    ${!hayStock ? ' <span class="sin-stock-badge">Sin stock</span>' : ''}
  </button>`;
}

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}