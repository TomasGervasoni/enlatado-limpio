/**
 * catalogo.js — Página de catálogo (grilla + búsqueda simple)
 * Mobile-first, usa variables CSS de theme.css
 */

import { catalogoApi } from '../api.js';
import { cart } from '../cart.js';
import { toast } from '../toast.js';
import { navigate, urlFor } from '../router.js';
import { formatPrice } from '../cart.js';

let currentPage = 1;
const pageSize = 20;
let searchTerm = '';
let isLoading = false;
let hasMore = true;

/**
 * Renderiza la página de catálogo
 * @returns {HTMLElement}
 */
export function createCatalogoPage() {
  const section = document.createElement('section');
  section.className = 'catalogo-page';
  section.setAttribute('aria-label', 'Catálogo de productos');
  
  section.innerHTML = `
    <header class="catalogo-header">
      <div class="catalogo-header-content">
        <h1>Catálogo</h1>
        <div class="catalogo-search" role="search">
          <label for="search-input" class="visually-hidden">Buscar productos</label>
          <input type="search" id="search-input" placeholder="Buscar por nombre o código..." autocomplete="off" aria-describedby="search-hint">
          <span id="search-hint" class="visually-hidden">Escribí para filtrar la lista</span>
        </div>
      </div>
    </header>
    
    <main class="catalogo-main">
      <div class="catalogo-result-info" aria-live="polite" hidden></div>
      <div class="catalogo-grid" role="list" aria-label="Productos"></div>
      <div class="cargando" hidden>
        <div class="spinner" aria-hidden="true"></div>
        <p>Cargando productos...</p>
      </div>
      <div class="catalogo-empty" hidden>
        <p>No se encontraron productos</p>
      </div>
      <button class="btn btn-secondary btn-load-more" hidden>
        Cargar más
      </button>
    </main>
  `;
  
  const searchInput = section.querySelector('#search-input');
  const grid = section.querySelector('.catalogo-grid');
  const loading = section.querySelector('.cargando');
  const empty = section.querySelector('.catalogo-empty');
  const loadMoreBtn = section.querySelector('.btn-load-more');
  const resultInfo = section.querySelector('.catalogo-result-info');
  
  // Búsqueda con debounce
  let searchDebounce = null;
  searchInput.addEventListener('input', (e) => {
    clearTimeout(searchDebounce);
    searchDebounce = setTimeout(() => {
      searchTerm = e.target.value.trim();
      currentPage = 1;
      loadProductos(grid, loading, empty, loadMoreBtn, resultInfo, true);
    }, 300);
  });
  
  // Cargar más
  loadMoreBtn.addEventListener('click', () => {
    currentPage++;
    loadProductos(grid, loading, empty, loadMoreBtn, resultInfo, false);
  });
  
  // Carga inicial
  loadProductos(grid, loading, empty, loadMoreBtn, resultInfo, true);
  
  return section;
}

/**
 * Carga productos del catálogo
 */
async function loadProductos(grid, loading, empty, loadMoreBtn, resultInfo, replace) {
  if (isLoading) return;
  isLoading = true;
  
  if (replace) {
    grid.innerHTML = '';
    loading.hidden = false;
    empty.hidden = true;
    loadMoreBtn.hidden = true;
  } else {
    loadMoreBtn.disabled = true;
    loadMoreBtn.textContent = 'Cargando...';
  }
  
  try {
    const data = await catalogoApi.listar({ page: currentPage, pageSize, q: searchTerm });
    
    if (replace) {
      loading.hidden = true;
    }
    
    if (data.Data && data.Data.length > 0) {
      hasMore = currentPage < data.TotalPages;
      renderProductos(data.Data, grid);
      updateResultInfo(resultInfo, data);
      loadMoreBtn.hidden = !hasMore;
    } else {
      hasMore = false;
      if (replace) {
        empty.hidden = false;
        grid.innerHTML = '';
      }
      loadMoreBtn.hidden = true;
    }
  } catch (error) {
    console.error('Error cargando catálogo:', error);
    toast.error('No se pudo cargar el catálogo. Intentá de nuevo.');
    if (replace) {
      loading.hidden = true;
      empty.hidden = false;
      empty.querySelector('p').textContent = 'Error al cargar. Tocá para reintentar.';
      empty.onclick = () => loadProductos(grid, loading, empty, loadMoreBtn, resultInfo, true);
    }
  } finally {
    isLoading = false;
    loadMoreBtn.disabled = false;
    loadMoreBtn.textContent = 'Cargar más';
  }
}

/**
 * Renderiza tarjetas de productos
 */
function renderProductos(productos, grid) {
  for (const prod of productos) {
    const card = createProductoCard(prod);
    grid.appendChild(card);
  }
}

/**
 * Crea tarjeta de producto
 */
function createProductoCard(prod) {
  const article = document.createElement('article');
  article.className = 'producto-card';
  article.setAttribute('role', 'listitem');
  
  const tieneVariantes = prod.TieneVariantes;
  const stock = prod.StockActual;
  const hayStock = stock > 0;
  
  article.innerHTML = `
    ${prod.ImagenUrl ? `
      <div class="producto-imagen">
        <img src="${escapeHtml(prod.ImagenUrl)}" alt="" loading="lazy">
        ${!hayStock ? '<span class="producto-sin-stock-badge">Sin stock</span>' : ''}
      </div>
    ` : `
      <div class="producto-imagen placeholder" aria-hidden="true">
        <span>📦</span>
        ${!hayStock ? '<span class="producto-sin-stock-badge">Sin stock</span>' : ''}
      </div>
    `}
    <div class="producto-info">
      <h3 class="producto-nombre">${escapeHtml(prod.Nombre)}</h3>
      ${prod.Codigo ? `<p class="producto-codigo">Cód: ${escapeHtml(prod.Codigo)}</p>` : ''}
      <p class="producto-precio">${formatPrice(prod.PrecioLista)}</p>
      <div class="producto-stock">
        ${hayStock 
          ? `<span class="stock-disponible" aria-label="Stock disponible">${tieneVariantes ? 'Con variantes' : `${stock} ${prod.Unidad.toLowerCase()}(s) disponible${stock !== 1 ? 's' : ''}`}</span>`
          : `<span class="stock-agotado" aria-label="Sin stock">Agotado</span>`
        }
      </div>
      <button class="btn btn-primary btn-ver-producto" 
              data-id="${prod.Id}" 
              ${!hayStock ? 'disabled' : ''}
              aria-label="${hayStock ? `Ver ${escapeHtml(prod.Nombre)}` : 'Producto sin stock'}">
        ${hayStock ? 'Ver detalle' : 'Sin stock'}
      </button>
    </div>
  `;
  
  // Click en "Ver detalle"
  article.querySelector('.btn-ver-producto').addEventListener('click', () => {
    navigate(`/producto/${prod.Id}`);
  });
  
  // Click en la tarjeta completa (excepto botón) también navega
  article.addEventListener('click', (e) => {
    if (!e.target.closest('.btn')) {
      navigate(`/producto/${prod.Id}`);
    }
  });
  
  return article;
}

/**
 * Actualiza info de resultados
 */
function updateResultInfo(element, data) {
  if (searchTerm) {
    element.textContent = `${data.TotalItems} resultado${data.TotalItems !== 1 ? 's' : ''} para "${escapeHtml(searchTerm)}"`;
  } else {
    element.textContent = `${data.TotalItems} producto${data.TotalItems !== 1 ? 's' : ''} en catálogo`;
  }
  element.hidden = false;
}

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}