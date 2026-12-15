/**
 * carrito.js — Página del carrito (localStorage)
 * Permite modificar cantidades, eliminar items, ver total
 */

import { cart, formatPrice } from '../cart.js';
import { toast } from '../toast.js';
import { navigate } from '../router.js';

/**
 * Renderiza la página del carrito
 * @returns {HTMLElement}
 */
export function createCarritoPage() {
  const section = document.createElement('section');
  section.className = 'carrito-page';
  section.setAttribute('aria-label', 'Carrito de compras');
  
  section.innerHTML = `
    <header class="carrito-header">
      <h1>Carrito</h1>
      <span class="carrito-count" aria-live="polite">0 items</span>
    </header>
    
    <main class="carrito-main">
      <div class="carrito-vacio" hidden>
        <div class="carrito-vacio-icon" aria-hidden="true">🛒</div>
        <p>Tu carrito está vacío</p>
        <a href="#/" class="btn btn-primary">Ir al catálogo</a>
      </div>
      
      <div class="carrito-contenido" hidden>
        <div class="carrito-items" role="list" aria-label="Productos en el carrito"></div>
        
        <aside class="carrito-resumen">
          <h2>Resumen</h2>
          <dl class="resumen-detalle">
            <div><dt>Subtotal</dt><dd class="resumen-subtotal">$0</dd></div>
            <div><dt>Envío</dt><dd class="resumen-envio">A calcular</dd></div>
            <div class="resumen-total"><dt>Total</dt><dd class="resumen-total-valor">$0</dd></div>
          </dl>
          <p class="resumen-nota">El stock se reserva 15 min al iniciar el pago.</p>
          <button class="btn btn-primary btn-block btn-checkout" disabled>Iniciar compra</button>
          <button class="btn btn-secondary btn-block btn-vaciar" hidden>Vaciar carrito</button>
        </aside>
      </div>
    </main>
  `;
  
  const vacio = section.querySelector('.carrito-vacio');
  const contenido = section.querySelector('.carrito-contenido');
  const itemsContainer = section.querySelector('.carrito-items');
  const countEl = section.querySelector('.carrito-count');
  const subtotalEl = section.querySelector('.resumen-subtotal');
  const totalEl = section.querySelector('.resumen-total-valor');
  const checkoutBtn = section.querySelector('.btn-checkout');
  const vaciarBtn = section.querySelector('.btn-vaciar');
  
  // Suscribirse a cambios del carrito
  const unsubscribe = cart.subscribe(renderCarrito);
  
  // Cleanup
  section._cleanup = () => unsubscribe();
  
  // Render inicial
  renderCarrito(cart.getItems());
  
  // Eventos
  checkoutBtn.addEventListener('click', () => navigate('/checkout'));
  vaciarBtn.addEventListener('click', () => {
    if (confirm('¿Vaciar el carrito?')) {
      cart.clear();
      toast.info('Carrito vaciado');
    }
  });
  
  return section;
  
  function renderCarrito(items) {
    const count = cart.getCount();
    const total = cart.getTotal();
    
    countEl.textContent = `${count} item${count !== 1 ? 's' : ''}`;
    subtotalEl.textContent = formatPrice(total);
    totalEl.textContent = formatPrice(total);
    
    if (items.length === 0) {
      vacio.hidden = false;
      contenido.hidden = true;
      checkoutBtn.disabled = true;
      vaciarBtn.hidden = true;
      return;
    }
    
    vacio.hidden = true;
    contenido.hidden = false;
    checkoutBtn.disabled = false;
    vaciarBtn.hidden = false;
    
    itemsContainer.innerHTML = '';
    for (const item of items) {
      itemsContainer.appendChild(createItemElement(item));
    }
  }
  
  function createItemElement(item) {
    const article = document.createElement('article');
    article.className = 'carrito-item';
    article.setAttribute('role', 'listitem');
    
    const subtotal = item.precioUnitario * item.cantidad;
    const varianteTexto = item.varianteNombre ? ` — ${item.varianteNombre}` : '';
    
    article.innerHTML = `
      ${item.imagenUrl ? `
        <img src="${escapeHtml(item.imagenUrl)}" alt="" class="carrito-item-imagen" loading="lazy">
      ` : `
        <div class="carrito-item-imagen placeholder" aria-hidden="true">📦</div>
      `}
      <div class="carrito-item-info">
        <h3 class="carrito-item-nombre">${escapeHtml(item.productoNombre)}${varianteTexto}</h3>
        <p class="carrito-item-precio">${formatPrice(item.precioUnitario)} c/u</p>
        <div class="carrito-item-cantidad">
          <label for="cant-${item.productoId}-${item.varianteId || 0}" class="visually-hidden">Cantidad</label>
          <button type="button" class="btn-cantidad btn-restar" aria-label="Restar" data-action="restar">−</button>
          <input type="number" id="cant-${item.productoId}-${item.varianteId || 0}" class="cantidad-input" value="${item.cantidad}" min="1" max="99" aria-label="Cantidad" readonly>
          <button type="button" class="btn-cantidad btn-sumar" aria-label="Sumar" data-action="sumar">+</button>
        </div>
      </div>
      <div class="carrito-item-total">
        <span class="carrito-item-subtotal">${formatPrice(subtotal)}</span>
        <button type="button" class="btn-eliminar" aria-label="Eliminar ${escapeHtml(item.productoNombre)}" data-action="eliminar">
          <span aria-hidden="true">🗑</span>
        </button>
      </div>
    `;
    
    const input = article.querySelector('.cantidad-input');
    const btnRestar = article.querySelector('[data-action="restar"]');
    const btnSumar = article.querySelector('[data-action="sumar"]');
    const btnEliminar = article.querySelector('[data-action="eliminar"]');
    
    btnRestar.addEventListener('click', () => {
      const val = parseInt(input.value, 10);
      if (val > 1) {
        cart.setCantidad(item.productoId, item.varianteId, val - 1);
      }
    });
    
    btnSumar.addEventListener('click', () => {
      const val = parseInt(input.value, 10);
      if (val < 99) {
        cart.setCantidad(item.productoId, item.varianteId, val + 1);
      }
    });
    
    input.addEventListener('change', () => {
      let val = parseInt(input.value, 10) || 1;
      val = Math.max(1, Math.min(val, 99));
      cart.setCantidad(item.productoId, item.varianteId, val);
    });
    
    btnEliminar.addEventListener('click', () => {
      cart.remove(item.productoId, item.varianteId);
      toast.info(`${item.productoNombre} eliminado del carrito`);
    });
    
    return article;
  }
}

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}