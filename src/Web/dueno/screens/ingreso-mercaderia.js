/**
 * ingreso-mercaderia.js — Pantalla de ingreso de mercadería escaneando
 * Lista {codigo, cantidad}, confirma todo junto → endpoint recepción
 */

import { api } from '../../shared/api.js';
import { navigate, showToast } from '../router.js';

let ingresoItems = [];
let comprasPendientes = [];

/**
 * Crea la pantalla de ingreso de mercadería
 * @param {Object|null} user - Usuario autenticado
 * @returns {HTMLElement}
 */
export async function renderIngresoMercaderia(user) {
  const section = document.createElement('section');
  section.className = 'screen-ingreso';
  section.setAttribute('aria-label', 'Ingreso de mercadería');

  // Cargar compras pendientes para asociar
  try {
    const response = await api.get('/compras?estado=Pendiente&pageSize=50');
    comprasPendientes = response?.data || [];
  } catch (err) {
    console.warn('[Ingreso] No se pudieron cargar compras pendientes:', err.message);
  }

  section.innerHTML = `
    <header class="screen-header">
      <h1>Ingreso de mercadería</h1>
      <p class="screen-subtitle">Escaneá o ingresá códigos y cantidades, luego confirmá todo junto</p>
    </header>

    <section class="ingreso-section" aria-labelledby="ingreso-title">
      <div class="section-header-row">
        <h2 id="ingreso-title" class="section-title">
          <span class="section-icon" aria-hidden="true">📦</span>
          Items a recibir
        </h2>
        <span class="items-count" id="itemsCount" aria-live="polite">${ingresoItems.length} items</span>
      </div>

      <div class="scan-input-row">
        <div class="form-field flex-1">
          <label for="scanInput">Código de barras</label>
          <div class="input-with-btn">
            <input type="text" id="scanInput" placeholder="Escaneá o escribí el código..." autocomplete="off" aria-describedby="scanInputHelp">
            <button type="button" class="btn btn-secondary" id="scanBtn" aria-label="Abrir escáner">
              📷
            </button>
          </div>
          <div id="scanInputHelp" class="form-hint">Presioná Enter o tocá 📷 para escanear</div>
        </div>
        <div class="form-field cantidad-field">
          <label for="cantidadInput">Cantidad</label>
          <input type="number" id="cantidadInput" name="cantidad" min="1" step="1" value="1" inputmode="numeric" required>
        </div>
        <button type="button" class="btn btn-primary btn-add" id="addItemBtn" aria-label="Agregar item">
          <span aria-hidden="true">+</span> Agregar
        </button>
      </div>

      <div class="items-list-container">
        <ul class="items-list" id="itemsList" role="list" aria-label="Lista de items a recibir">
          ${renderItemsList()}
        </ul>
        ${ingresoItems.length === 0 ? `
          <div class="empty-state" id="emptyState">
            <span class="empty-icon" aria-hidden="true">📦</span>
            <p>No hay items agregados</p>
            <small>Escaneá un código o ingresalo manualmente</small>
          </div>
        ` : ''}
      </div>
    </section>

    <section class="compra-section" aria-labelledby="compra-title">
      <h2 id="compra-title" class="section-title">
        <span class="section-icon" aria-hidden="true">📋</span>
        Asociar a orden de compra (opcional)
      </h2>
      <div class="form-field">
        <label for="compraSelect">Orden de compra</label>
        <select id="compraSelect" name="compraId">
          <option value="">— Sin asociar (ingreso directo) —</option>
          ${comprasPendientes.map(c => `
            <option value="${c.id}">OC #${c.id} — ${escapeHtml(c.proveedorNombre)} — ${formatCurrency(c.total)}</option>
          `).join('')}
        </select>
      </div>
    </section>

    <section class="observaciones-section" aria-labelledby="obs-title">
      <h2 id="obs-title" class="section-title">
        <span class="section-icon" aria-hidden="true">📝</span>
        Observaciones
      </h2>
      <div class="form-field">
        <label for="observaciones">Observaciones del ingreso</label>
        <textarea id="observaciones" name="observaciones" rows="3" placeholder="Ej: Mercadería recibida en buen estado, factura adjunta..."></textarea>
      </div>
    </section>

    <div class="actions-bar">
      <button type="button" class="btn btn-secondary btn-block" id="clearAllBtn" ${ingresoItems.length === 0 ? 'disabled' : ''}>
        Limpiar todo
      </button>
      <button type="button" class="btn btn-primary btn-block btn-lg" id="confirmBtn" ${ingresoItems.length === 0 ? 'disabled' : ''}>
        <span aria-hidden="true">✓</span> Confirmar ingreso (${ingresoItems.length} items)
      </button>
    </div>

    <!-- Toast container -->
    <div id="toastContainer" aria-live="polite" aria-atomic="true"></div>
  `;

  // Event listeners
  setupEventListeners(section);

  return section;
}

function renderItemsList() {
  return ingresoItems.map((item, index) => `
    <li class="item-row" data-index="${index}" role="listitem">
      <div class="item-info">
        <code class="item-codigo">${escapeHtml(item.codigo)}</code>
        <span class="item-producto">${escapeHtml(item.productoNombre || 'Producto no encontrado')}</span>
        ${item.varianteNombre ? `<span class="item-variante">${escapeHtml(item.varianteNombre)}</span>` : ''}
        ${item.error ? `<span class="item-error" aria-label="Error: ${escapeHtml(item.error)}">⚠️ ${escapeHtml(item.error)}</span>` : ''}
      </div>
      <div class="item-cantidad">
        <input type="number" class="cantidad-input" value="${item.cantidad}" min="1" step="1" data-index="${index}" aria-label="Cantidad para ${escapeHtml(item.codigo)}">
      </div>
      <button type="button" class="btn btn-ghost btn-sm btn-remove" data-index="${index}" aria-label="Eliminar ${escapeHtml(item.codigo)}">
        🗑️
      </button>
    </li>
  `).join('');
}

function setupEventListeners(section) {
  const scanInput = section.querySelector('#scanInput');
  const cantidadInput = section.querySelector('#cantidadInput');
  const scanBtn = section.querySelector('#scanBtn');
  const addItemBtn = section.querySelector('#addItemBtn');
  const itemsList = section.querySelector('#itemsList');
  const emptyState = section.querySelector('#emptyState');
  const clearAllBtn = section.querySelector('#clearAllBtn');
  const confirmBtn = section.querySelector('#confirmBtn');
  const compraSelect = section.querySelector('#compraSelect');
  const observaciones = section.querySelector('#observaciones');

  // Agregar item con Enter en código
  scanInput?.addEventListener('keydown', (e) => {
    if (e.key === 'Enter') {
      e.preventDefault();
      agregarItem();
    }
  });

  // Botón escanear → navegar a pantalla de escaneo
  scanBtn?.addEventListener('click', () => {
    // Guardar estado actual en sessionStorage para recuperar al volver
    sessionStorage.setItem('ingresoItems', JSON.stringify(ingresoItems));
    sessionStorage.setItem('ingresoCompraId', compraSelect?.value || '');
    sessionStorage.setItem('ingresoObservaciones', observaciones?.value || '');
    navigate('#/escanear');
  });

  // Botón agregar
  addItemBtn?.addEventListener('click', agregarItem);

  // Delegación para lista de items
  itemsList?.addEventListener('change', (e) => {
    if (e.target.matches('.cantidad-input')) {
      const index = parseInt(e.target.dataset.index, 10);
      const cantidad = parseInt(e.target.value, 10);
      if (!isNaN(cantidad) && cantidad > 0 && ingresoItems[index]) {
        ingresoItems[index].cantidad = cantidad;
        updateUI();
      }
    }
  });

  itemsList?.addEventListener('click', (e) => {
    if (e.target.closest('.btn-remove')) {
      const index = parseInt(e.target.closest('.btn-remove').dataset.index, 10);
      eliminarItem(index);
    }
  });

  // Limpiar todo
  clearAllBtn?.addEventListener('click', () => {
    if (confirm('¿Eliminar todos los items?')) {
      ingresoItems = [];
      updateUI();
    }
  });

  // Confirmar ingreso
  confirmBtn?.addEventListener('click', confirmarIngreso);

  // Cargar estado guardado al volver de escanear
  loadSavedState();
}

function agregarItem() {
  const scanInput = document.querySelector('#scanInput');
  const cantidadInput = document.querySelector('#cantidadInput');
  const codigo = scanInput?.value.trim();
  const cantidad = parseInt(cantidadInput?.value, 10) || 1;

  if (!codigo) {
    showToast('Ingresá un código de barras', 'warning');
    scanInput?.focus();
    return;
  }

  if (cantidad < 1) {
    showToast('La cantidad debe ser al menos 1', 'warning');
    cantidadInput?.focus();
    return;
  }

  // Verificar si ya existe
  const existingIndex = ingresoItems.findIndex(item => item.codigo === codigo);
  if (existingIndex >= 0) {
    ingresoItems[existingIndex].cantidad += cantidad;
    showToast(`Cantidad actualizada para ${codigo}`, 'info');
  } else {
    // Buscar info del producto (async, no bloqueante)
    buscarInfoProducto(codigo).then(info => {
      ingresoItems.push({
        codigo,
        cantidad,
        productoNombre: info?.productoNombre,
        varianteNombre: info?.varianteNombre,
        error: info?.error
      });
      updateUI();
    });
  }

  scanInput.value = '';
  cantidadInput.value = '1';
  scanInput.focus();
  updateUI();
}

async function buscarInfoProducto(codigo) {
  try {
    const result = await api.get(`/scan/${encodeURIComponent(codigo)}`);
    if (result.tipo === 'Variante') {
      return {
        productoNombre: result.productoNombre,
        varianteNombre: result.varianteNombre
      };
    } else if (result.tipo === 'Producto') {
      return {
        productoNombre: result.productoNombre,
        varianteNombre: null
      };
    }
  } catch (err) {
    return { error: 'No encontrado en catálogo' };
  }
  return { error: 'No encontrado' };
}

function eliminarItem(index) {
  ingresoItems.splice(index, 1);
  updateUI();
}

function updateUI() {
  const itemsList = document.querySelector('#itemsList');
  const emptyState = document.querySelector('#emptyState');
  const itemsCount = document.querySelector('#itemsCount');
  const clearAllBtn = document.querySelector('#clearAllBtn');
  const confirmBtn = document.querySelector('#confirmBtn');

  if (itemsList) itemsList.innerHTML = renderItemsList();
  if (emptyState) emptyState.style.display = ingresoItems.length === 0 ? 'flex' : 'none';
  if (itemsCount) itemsCount.textContent = `${ingresoItems.length} item${ingresoItems.length !== 1 ? 's' : ''}`;
  if (clearAllBtn) clearAllBtn.disabled = ingresoItems.length === 0;
  if (confirmBtn) {
    confirmBtn.disabled = ingresoItems.length === 0;
    confirmBtn.innerHTML = `<span aria-hidden="true">✓</span> Confirmar ingreso (${ingresoItems.length} item${ingresoItems.length !== 1 ? 's' : ''})`;
  }
}

function loadSavedState() {
  const savedItems = sessionStorage.getItem('ingresoItems');
  const savedCompraId = sessionStorage.getItem('ingresoCompraId');
  const savedObservaciones = sessionStorage.getItem('ingresoObservaciones');

  if (savedItems) {
    try {
      ingresoItems = JSON.parse(savedItems);
      updateUI();
    } catch (err) {
      console.warn('[Ingreso] Error restaurando items:', err);
    }
  }
  if (savedCompraId) {
    const compraSelect = document.querySelector('#compraSelect');
    if (compraSelect) compraSelect.value = savedCompraId;
  }
  if (savedObservaciones) {
    const observaciones = document.querySelector('#observaciones');
    if (observaciones) observaciones.value = savedObservaciones;
  }

  // Limpiar sessionStorage después de cargar
  sessionStorage.removeItem('ingresoItems');
  sessionStorage.removeItem('ingresoCompraId');
  sessionStorage.removeItem('ingresoObservaciones');
}

async function confirmarIngreso() {
  const confirmBtn = document.querySelector('#confirmBtn');
  const compraSelect = document.querySelector('#compraSelect');
  const observaciones = document.querySelector('#observaciones');

  if (ingresoItems.length === 0) {
    showToast('No hay items para confirmar', 'warning');
    return;
  }

  confirmBtn.disabled = true;
  confirmBtn.innerHTML = '<span class="spinner" aria-hidden="true"></span> Confirmando...';

  try {
    const compraId = compraSelect?.value ? parseInt(compraSelect.value, 10) : null;

    if (compraId) {
      // Usar endpoint de recepción de compra existente
      const detalles = await Promise.all(
        ingresoItems.map(async item => ({
          compraDetalleId: await resolverCompraDetalleId(compraId, item.codigo),
          cantidadRecibida: item.cantidad,
          observaciones: observaciones?.value || ''
        }))
      ).then(results => results.filter(d => d.compraDetalleId));

      if (detalles.length === 0) {
        throw new Error('Ningún código coincide con la orden de compra seleccionada');
      }

      await api.post(`/compras/${compraId}/recepcion`, { detalles });
      showToast('Recepción registrada correctamente', 'success');
    } else {
      // Ingreso directo sin orden de compra - usar ajuste de stock por cada item
      for (const item of ingresoItems) {
        await api.post('/productos/ajuste-stock', {
          productoId: await resolverProductoId(item.codigo),
          varianteId: await resolverVarianteId(item.codigo),
          cantidad: item.cantidad,
          motivo: 'InventarioInicial'
        });
      }
      showToast('Ingreso directo registrado correctamente', 'success');
    }

    // Limpiar formulario
    ingresoItems = [];
    if (observaciones) observaciones.value = '';
    if (compraSelect) compraSelect.value = '';
    updateUI();

  } catch (err) {
    showToast('Error al confirmar: ' + err.message, 'error');
  } finally {
    confirmBtn.disabled = false;
    confirmBtn.innerHTML = `<span aria-hidden="true">✓</span> Confirmar ingreso (${ingresoItems.length} item${ingresoItems.length !== 1 ? 's' : ''})`;
  }
}

async function resolverCompraDetalleId(compraId, codigo) {
  try {
    // Buscar el detalle de compra que coincida con el código
    const compra = await api.get(`/compras/${compraId}`);
    const detalle = compra.detalles?.find(d => {
      // Comparar por SKU de variante o código de producto
      return d.variante?.sku === codigo || d.producto?.codigo === codigo || d.producto?.atributos?.codigoBarras === codigo;
    });
    return detalle?.id;
  } catch {
    return null;
  }
}

async function resolverProductoId(codigo) {
  try {
    const result = await api.get(`/scan/${encodeURIComponent(codigo)}`);
    return result.productoId;
  } catch {
    return null;
  }
}

async function resolverVarianteId(codigo) {
  try {
    const result = await api.get(`/scan/${encodeURIComponent(codigo)}`);
    return result.varianteId;
  } catch {
    return null;
  }
}

// Utilidades
function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}

function formatCurrency(amount) {
  return new Intl.NumberFormat('es-AR', {
    style: 'currency',
    currency: 'ARS',
    minimumFractionDigits: 0,
    maximumFractionDigits: 0
  }).format(amount);
}

export default { renderIngresoMercaderia };