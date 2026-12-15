/**
 * productos.js — Pantalla de productos y variantes
 * Alta con variantes talle/color (grilla talle x color), stock mínimo por variante, historial de movimientos (solo lectura)
 */

import { api, getAccessToken } from '../../shared/api.js';
import { navigate, showToast } from '../router.js';

let productosCache = [];
let productoSeleccionado = null;
let vistaActual = 'lista'; // 'lista' | 'crear' | 'editar' | 'detalle'

/**
 * Crea la pantalla de productos
 * @param {Object|null} user - Usuario autenticado
 * @returns {HTMLElement}
 */
export async function renderProductos(user) {
  const section = document.createElement('section');
  section.className = 'screen-productos';
  section.setAttribute('aria-label', 'Productos y variantes');

  // Cargar productos
  await cargarProductos();

  section.innerHTML = renderProductosHTML();

  setupEventListeners(section);

  return section;
}

function renderProductosHTML() {
  if (vistaActual === 'lista') {
    return renderListaProductos();
  } else if (vistaActual === 'crear') {
    return renderFormularioProducto();
  } else if (vistaActual === 'editar') {
    return renderFormularioProducto(true);
  } else if (vistaActual === 'detalle') {
    return renderDetalleProducto();
  }
  return '';
}

function renderListaProductos() {
  return `
    <header class="screen-header">
      <div class="header-row">
        <div>
          <h1>Productos</h1>
          <p class="screen-subtitle">${productosCache.length} productos · Stock solo se modifica vía movimientos</p>
        </div>
        <button class="btn btn-primary btn-lg" id="nuevoProductoBtn">
          <span class="btn-icon" aria-hidden="true">➕</span>
          Nuevo producto
        </button>
      </div>
    </header>

    <div class="filtros-bar">
      <div class="form-field flex-1">
        <label for="searchProductos">Buscar</label>
        <input type="search" id="searchProductos" placeholder="Código, nombre, código de barras..." aria-label="Buscar productos">
      </div>
      <div class="form-field">
        <label for="filterStock">Stock</label>
        <select id="filterStock" aria-label="Filtrar por stock">
          <option value="">Todos</option>
          <option value="bajo">Stock bajo</option>
          <option value="cero">Sin stock</option>
          <option value="con-stock">Con stock</option>
        </select>
      </div>
      <div class="form-field">
        <label for="filterVariantes">Variantes</label>
        <select id="filterVariantes" aria-label="Filtrar por variantes">
          <option value="">Todas</option>
          <option value="con-variantes">Con variantes</option>
          <option value="sin-variantes">Sin variantes</option>
        </select>
      </div>
    </div>

    <div class="table-wrapper">
      <table class="productos-table" role="table" aria-label="Lista de productos">
        <thead>
          <tr>
            <th scope="col">Código</th>
            <th scope="col">Nombre</th>
            <th scope="col">Variantes</th>
            <th scope="col">Stock actual</th>
            <th scope="col">Stock mínimo</th>
            <th scope="col">Precio lista</th>
            <th scope="col">Estado</th>
            <th scope="col">Acciones</th>
          </tr>
        </thead>
        <tbody id="productosBody">
          ${productosCache.map(p => renderProductoRow(p)).join('')}
        </tbody>
      </table>
    </div>

    ${productosCache.length === 0 ? `
      <div class="empty-state">
        <span class="empty-icon" aria-hidden="true">🏷️</span>
        <p>No hay productos creados</p>
        <button class="btn btn-primary" id="nuevoProductoBtn2">Crear primer producto</button>
      </div>
    ` : ''}
  `;
}

function renderProductoRow(producto) {
  const stockTotal = producto.tieneVariantes
    ? (producto.variantes?.reduce((sum, v) => sum + (v.stockActual || 0), 0) || 0)
    : (producto.stockActual || 0);
  const stockMinTotal = producto.tieneVariantes
    ? (producto.variantes?.reduce((sum, v) => sum + (v.stockMinimo || 0), 0) || 0)
    : (producto.stockMinimo || 0);
  const stockBajo = stockTotal <= stockMinTotal && stockTotal > 0;
  const sinStock = stockTotal === 0;

  return `
    <tr data-id="${producto.id}" class="${stockBajo ? 'stock-bajo' : ''} ${sinStock ? 'sin-stock' : ''} ${!producto.activo ? 'inactivo' : ''}">
      <td><code>${escapeHtml(producto.codigo)}</code></td>
      <td>${escapeHtml(producto.nombre)}</td>
      <td>
        ${producto.tieneVariantes
          ? `<span class="badge variantes-badge">${producto.variantes?.length || 0} variantes</span>`
          : '<span class="badge simple-badge">Simple</span>'
        }
      </td>
      <td class="${stockBajo ? 'warning' : ''} ${sinStock ? 'error' : ''}">${stockTotal}</td>
      <td>${stockMinTotal}</td>
      <td>${formatCurrency(producto.precioLista)}</td>
      <td>
        <span class="estado-badge ${producto.activo ? 'activo' : 'inactivo'}">
          ${producto.activo ? '✅ Activo' : '⏸️ Inactivo'}
        </span>
      </td>
      <td>
        <div class="acciones-cell">
          <button class="btn btn-ghost btn-sm btn-ver" data-id="${producto.id}" aria-label="Ver ${escapeHtml(producto.nombre)}">👁️</button>
          <button class="btn btn-ghost btn-sm btn-editar" data-id="${producto.id}" aria-label="Editar ${escapeHtml(producto.nombre)}">✏️</button>
          ${producto.activo
            ? `<button class="btn btn-ghost btn-sm btn-desactivar" data-id="${producto.id}" aria-label="Desactivar ${escapeHtml(producto.nombre)}">⏸️</button>`
            : `<button class="btn btn-ghost btn-sm btn-activar" data-id="${producto.id}" aria-label="Activar ${escapeHtml(producto.nombre)}">▶️</button>`
          }
        </div>
      </td>
    </tr>
  `;
}

function renderFormularioProducto(editar = false) {
  const p = productoSeleccionado || {};
  const tallesUnicos = [...new Set(p.variantes?.map(v => v.talle).filter(Boolean) || [])].sort();
  const coloresUnicos = [...new Set(p.variantes?.map(v => v.color).filter(Boolean) || [])].sort();
  const variantes = p.variantes || [];

  return `
    <header class="screen-header">
      <div class="header-row">
        <div>
          <h1>${editar ? 'Editar' : 'Nuevo'} producto</h1>
          <p class="screen-subtitle">${editar ? `Editando: ${escapeHtml(p.nombre)}` : 'Completá los datos del producto'}</p>
        </div>
      </div>
    </header>

    <form id="productoForm" class="producto-form" novalidate>
      <section class="form-section" aria-labelledby="datos-title">
        <h2 id="datos-title" class="section-title">Datos principales</h2>
        <div class="form-grid">
          <div class="form-field">
            <label for="codigo">Código (SKU) *</label>
            <input type="text" id="codigo" name="codigo" value="${escapeHtml(p.codigo || '')}" required maxlength="50" ${editar ? 'readonly' : ''} aria-describedby="codigoHelp">
            <div id="codigoHelp" class="form-hint">Único por sucursal. No editable si ya existe.</div>
          </div>
          <div class="form-field">
            <label for="nombre">Nombre *</label>
            <input type="text" id="nombre" name="nombre" value="${escapeHtml(p.nombre || '')}" required maxlength="200">
          </div>
          <div class="form-field">
            <label for="descripcion">Descripción</label>
            <textarea id="descripcion" name="descripcion" rows="2" maxlength="1000">${escapeHtml(p.descripcion || '')}</textarea>
          </div>
          <div class="form-field">
            <label for="unidad">Unidad *</label>
            <select id="unidad" name="unidad" required>
              <option value="Unidad" ${p.unidad === 'Unidad' ? 'selected' : ''}>Unidad</option>
              <option value="Kilogramo" ${p.unidad === 'Kilogramo' ? 'selected' : ''}>Kilogramo</option>
              <option value="Metro" ${p.unidad === 'Metro' ? 'selected' : ''}>Metro</option>
              <option value="Litro" ${p.unidad === 'Litro' ? 'selected' : ''}>Litro</option>
              <option value="Pack" ${p.unidad === 'Pack' ? 'selected' : ''}>Pack</option>
              <option value="Caja" ${p.unidad === 'Caja' ? 'selected' : ''}>Caja</option>
            </select>
          </div>
          <div class="form-field">
            <label for="precioLista">Precio de lista *</label>
            <input type="number" id="precioLista" name="precioLista" step="0.01" min="0" value="${p.precioLista || ''}" required>
          </div>
          <div class="form-field">
            <label for="precioCosto">Precio de costo *</label>
            <input type="number" id="precioCosto" name="precioCosto" step="0.01" min="0" value="${p.precioCosto || ''}" required>
          </div>
          <div class="form-field">
            <label for="tieneVariantes">Tiene variantes (talle/color)</label>
            <input type="checkbox" id="tieneVariantes" name="tieneVariantes" ${p.tieneVariantes ? 'checked' : ''}>
          </div>
        </div>
      </section>

      <section class="form-section" aria-labelledby="stock-title">
        <h2 id="stock-title" class="section-title">Stock mínimo <span class="required" aria-hidden="true">*</span></h2>
        <div class="form-grid">
          ${!p.tieneVariantes ? `
            <div class="form-field">
              <label for="stockMinimo">Stock mínimo (producto simple)</label>
              <input type="number" id="stockMinimo" name="stockMinimo" min="0" value="${p.stockMinimo || 5}" required>
            </div>
          ` : ''}
        </div>
      </section>

      ${p.tieneVariantes ? renderVariantesGrid(variantes, tallesUnicos, coloresUnicos) : ''}

      <section class="form-section" aria-labelledby="atributos-title">
        <h2 id="atributos-title" class="section-title">Atributos adicionales</h2>
        <div class="form-field">
          <label for="categoria">Categoría</label>
          <input type="text" id="categoria" name="categoria" value="${escapeHtml(p.atributos?.categoria || '')}" maxlength="100">
        </div>
        <div class="form-field">
          <label for="codigoBarras">Código de barras (EAN-13)</label>
          <input type="text" id="codigoBarras" name="codigoBarras" value="${escapeHtml(p.atributos?.codigoBarras || '')}" maxlength="13" pattern="[0-9]{13}" inputmode="numeric">
        </div>
        <div class="form-field">
          <label for="permiteSinStock">Permite vender sin stock</label>
          <input type="checkbox" id="permiteSinStock" name="permiteSinStock" ${p.atributos?.permiteSinStock === 'true' ? 'checked' : ''}>
        </div>
      </section>

      ${editar ? `
      <section class="form-section">
        <div class="form-field">
          <label for="fotoProducto">Foto del producto</label>
          <input type="file" id="fotoProducto" accept="image/*">
          <small>Se convierte sola a un formato liviano (WebP). Se guarda en la carpeta del producto.</small>
        </div>
      </section>` : ''}

      <div class="form-actions">
        <button type="button" class="btn btn-secondary" id="cancelarFormBtn">Cancelar</button>
        <button type="submit" class="btn btn-primary btn-lg">
          <span aria-hidden="true">${editar ? '💾' : '➕'}</span> ${editar ? 'Guardar cambios' : 'Crear producto'}
        </button>
      </div>
    </form>
  `;
}

function renderVariantesGrid(variantes, tallesUnicos, coloresUnicos) {
  // Si no hay talles/colores definidos, usar defaults
  const talles = tallesUnicos.length > 0 ? tallesUnicos : ['Único'];
  const colores = coloresUnicos.length > 0 ? coloresUnicos : ['Único'];

  // Crear mapa para acceso rápido
  const variantesMap = new Map();
  variantes.forEach(v => {
    const key = `${v.talle || 'Único'}|${v.color || 'Único'}`;
    variantesMap.set(key, v);
  });

  return `
    <section class="form-section variantes-section" aria-labelledby="variantes-title">
      <div class="section-header-row">
        <h2 id="variantes-title" class="section-title">Variantes (grilla Talle × Color)</h2>
        <button type="button" class="btn btn-secondary btn-sm" id="gestionarTallesColoresBtn">Gestionar talles/colores</button>
      </div>

      <div class="variantes-grid-wrapper">
        <table class="variantes-grid" role="grid" aria-label="Grilla de variantes por talle y color">
          <thead>
            <tr>
              <th scope="col">Talle \ Color</th>
              ${colores.map(color => `<th scope="col">${escapeHtml(color)}</th>`).join('')}
            </tr>
          </thead>
          <tbody>
            ${talles.map(talle => `
              <tr>
                <th scope="row">${escapeHtml(talle)}</th>
                ${colores.map(color => {
                  const key = `${talle}|${color}`;
                  const v = variantesMap.get(key);
                  const varianteId = v?.id || `new-${talle}-${color}`;
                  const sku = v?.sku || `${varianteId}`;
                  const precioExtra = v?.precioExtra || 0;
                  const stockActual = v?.stockActual || 0;
                  const stockMinimo = v?.stockMinimo || 3;
                  const activa = v?.activa !== false;

                  return `
                    <td>
                      <fieldset class="variante-cell" data-talle="${escapeHtml(talle)}" data-color="${escapeHtml(color)}" data-variante-id="${varianteId}">
                        <legend class="visually-hidden">Variante ${escapeHtml(talle)} / ${escapeHtml(color)}</legend>
                        <div class="variante-inputs">
                          <input type="hidden" name="varianteId" value="${varianteId}">
                          <div class="form-field-mini">
                            <label>SKU</label>
                            <input type="text" name="sku" value="${escapeHtml(sku)}" maxlength="50" required>
                          </div>
                          <div class="form-field-mini">
                            <label>Precio extra</label>
                            <input type="number" name="precioExtra" step="0.01" min="0" value="${precioExtra}">
                          </div>
                          <div class="form-field-mini">
                            <label>Stock mín.</label>
                            <input type="number" name="stockMinimo" min="0" value="${stockMinimo}" required>
                          </div>
                          <div class="form-field-mini checkbox-field">
                            <label>
                              <input type="checkbox" name="activa" ${activa ? 'checked' : ''}> Activa
                            </label>
                          </div>
                          ${!v?.id ? `<button type="button" class="btn btn-ghost btn-xs btn-crear-variante" data-talle="${escapeHtml(talle)}" data-color="${escapeHtml(color)}" aria-label="Crear variante ${escapeHtml(talle)}/${escapeHtml(color)}">Crear</button>` : ''}
                        </div>
                      </fieldset>
                    </td>
                  `;
                }).join('')}
              </tr>
            `).join('')}
          </tbody>
        </table>
      </div>

      <details class="variantes-lista" open>
        <summary>Ver como lista (para editar stock mínimo individual)</summary>
        <div class="table-wrapper">
          <table class="variantes-lista-table" role="table">
            <thead>
              <tr>
                <th scope="col">Talle</th>
                <th scope="col">Color</th>
                <th scope="col">SKU</th>
                <th scope="col">Precio extra</th>
                <th scope="col">Stock actual</th>
                <th scope="col">Stock mín.</th>
                <th scope="col">Activa</th>
                <th scope="col">Acciones</th>
              </tr>
            </thead>
            <tbody>
              ${variantes.map(v => `
                <tr>
                  <td>${escapeHtml(v.talle || 'Único')}</td>
                  <td>${escapeHtml(v.color || 'Único')}</td>
                  <td><code>${escapeHtml(v.sku)}</code></td>
                  <td>${formatCurrency(v.precioExtra || 0)}</td>
                  <td>${v.stockActual || 0} <small>(solo lectura)</small></td>
                  <td>
                    <input type="number" class="variante-stock-min" data-id="${v.id}" min="0" value="${v.stockMinimo || 3}">
                  </td>
                  <td>
                    <input type="checkbox" class="variante-activa" data-id="${v.id}" ${v.activa ? 'checked' : ''}>
                  </td>
                  <td>
                    <button class="btn btn-ghost btn-sm btn-eliminar-variante" data-id="${v.id}" aria-label="Eliminar variante">🗑️</button>
                  </td>
                </tr>
              `).join('')}
            </tbody>
          </table>
        </div>
      </details>
    </section>
  `;
}

function renderDetalleProducto() {
  const p = productoSeleccionado;
  if (!p) return '<p>Producto no encontrado</p>';

  const movimientos = p.movimientos || [];

  return `
    <header class="screen-header">
      <div class="header-row">
        <div>
          <h1>${escapeHtml(p.nombre)}</h1>
          <p class="screen-subtitle">Código: ${escapeHtml(p.codigo)} · ${p.tieneVariantes ? 'Con variantes' : 'Producto simple'}</p>
        </div>
        <button class="btn btn-secondary" id="volverProductosBtn">Volver</button>
      </div>
    </header>

    <div class="detalle-grid">
      <section class="detalle-card" aria-labelledby="info-title">
        <h2 id="info-title" class="section-title">Información</h2>
        <dl class="info-list">
          <div><dt>Código</dt><dd><code>${escapeHtml(p.codigo)}</code></dd></div>
          <div><dt>Nombre</dt><dd>${escapeHtml(p.nombre)}</dd></div>
          <div><dt>Descripción</dt><dd>${escapeHtml(p.descripcion || '—')}</dd></div>
          <div><dt>Unidad</dt><dd>${escapeHtml(p.unidad)}</dd></div>
          <div><dt>Precio lista</dt><dd>${formatCurrency(p.precioLista)}</dd></div>
          <div><dt>Precio costo</dt><dd>${formatCurrency(p.precioCosto)}</dd></div>
          <div><dt>Categoría</dt><dd>${escapeHtml(p.atributos?.categoria || '—')}</dd></div>
          <div><dt>Código barras</dt><dd><code>${escapeHtml(p.atributos?.codigoBarras || '—')}</code></dd></div>
          <div><dt>Permite sin stock</dt><dd>${p.atributos?.permiteSinStock === 'true' ? 'Sí' : 'No'}</dd></div>
          <div><dt>Estado</dt><dd><span class="estado-badge ${p.activo ? 'activo' : 'inactivo'}">${p.activo ? 'Activo' : 'Inactivo'}</span></dd></div>
        </dl>
      </section>

      <section class="detalle-card" aria-labelledby="stock-title">
        <h2 id="stock-title" class="section-title">Stock actual</h2>
        ${p.tieneVariantes ? renderStockVariantes(p.variantes) : `
          <dl class="info-list">
            <div><dt>Stock actual</dt><dd><strong>${p.stockActual || 0}</strong></dd></div>
            <div><dt>Stock mínimo</dt><dd>${p.stockMinimo || 5}</dd></div>
            <div><dt>Estado</dt><dd class="${(p.stockActual || 0) <= (p.stockMinimo || 5) ? 'warning' : ''}">${(p.stockActual || 0) <= (p.stockMinimo || 5) ? '⚠️ Stock bajo' : '✅ OK'}</dd></div>
          </dl>
        `}
      </section>
    </div>

    <section class="detalle-card movimientos-section" aria-labelledby="movimientos-title">
      <h2 id="movimientos-title" class="section-title">
        <span class="section-icon" aria-hidden="true">📜</span>
        Historial de movimientos (solo lectura)
      </h2>
      ${movimientos.length === 0 ? `
        <div class="empty-state">
          <span class="empty-icon" aria-hidden="true">📜</span>
          <p>Sin movimientos registrados</p>
        </div>
      ` : `
        <div class="table-wrapper">
          <table class="movimientos-table" role="table">
            <thead>
              <tr>
                <th scope="col">Fecha</th>
                <th scope="col">Tipo</th>
                <th scope="col">Cantidad</th>
                <th scope="col">Stock result.</th>
                <th scope="col">Motivo</th>
                <th scope="col">Referencia</th>
                <th scope="col">Usuario</th>
              </tr>
            </thead>
            <tbody>
              ${movimientos.map(m => `
                <tr>
                  <td>${formatDateTime(m.fechaUtc)}</td>
                  <td><span class="tipo-badge ${m.tipo.toLowerCase()}">${escapeHtml(m.tipo)}</span></td>
                  <td class="${m.cantidad > 0 ? 'positivo' : 'negativo'}">${m.cantidad > 0 ? '+' : ''}${m.cantidad}</td>
                  <td>${m.stockResultante}</td>
                  <td>${escapeHtml(m.motivo || '—')}</td>
                  <td><code>${escapeHtml(m.referencia || '—')}</code></td>
                  <td>${escapeHtml(m.usuarioNombre || '—')}</td>
                </tr>
              `).join('')}
            </tbody>
          </table>
        </div>
      `}
    </section>
  `;
}

function renderStockVariantes(variantes) {
  return `
    <div class="table-wrapper">
      <table class="stock-variantes-table" role="table">
        <thead>
          <tr>
            <th scope="col">Variante</th>
            <th scope="col">Talle</th>
            <th scope="col">Color</th>
            <th scope="col">Stock actual</th>
            <th scope="col">Stock mín.</th>
            <th scope="col">Estado</th>
          </tr>
        </thead>
        <tbody>
          ${variantes.map(v => {
            const stock = v.stockActual || 0;
            const min = v.stockMinimo || 3;
            const estado = stock <= min && stock > 0 ? 'bajo' : (stock === 0 ? 'cero' : 'ok');
            return `
              <tr class="stock-${estado}">
                <td>${escapeHtml(v.nombre)}</td>
                <td>${escapeHtml(v.talle || 'Único')}</td>
                <td>${escapeHtml(v.color || 'Único')}</td>
                <td><strong>${stock}</strong></td>
                <td>${min}</td>
                <td>
                  <span class="estado-stock ${estado}">
                    ${estado === 'bajo' ? '⚠️ Bajo' : estado === 'cero' ? '🔴 Sin stock' : '✅ OK'}
                  </span>
                </td>
              </tr>
            `;
          }).join('')}
        </tbody>
      </table>
    </div>
  `;
}

async function cargarProductos() {
  try {
    const response = await api.get('/productos?pageSize=100');
    productosCache = response?.data || [];
  } catch (err) {
    console.error('[Productos] Error cargando:', err);
    productosCache = [];
  }
}

function setupEventListeners(section) {
  // Delegación para botones de la lista
  section.addEventListener('click', async (e) => {
    const target = e.target.closest('button');
    if (!target) return;

    if (target.matches('#nuevoProductoBtn, #nuevoProductoBtn2')) {
      vistaActual = 'crear';
      productoSeleccionado = null;
      refrescarVista(section);
    } else if (target.matches('.btn-ver')) {
      await verProducto(target.dataset.id);
    } else if (target.matches('.btn-editar')) {
      await editarProducto(target.dataset.id);
    } else if (target.matches('.btn-desactivar')) {
      await toggleActivo(target.dataset.id, false);
    } else if (target.matches('.btn-activar')) {
      await toggleActivo(target.dataset.id, true);
    } else if (target.matches('#volverProductosBtn')) {
      vistaActual = 'lista';
      productoSeleccionado = null;
      refrescarVista(section);
    } else if (target.matches('#cancelarFormBtn')) {
      vistaActual = 'lista';
      productoSeleccionado = null;
      refrescarVista(section);
    } else if (target.matches('.btn-crear-variante')) {
      // La grilla ya tiene los inputs, solo marcar que se creará al guardar
      target.textContent = '✓ Se creará';
      target.disabled = true;
    } else if (target.matches('.btn-eliminar-variante')) {
      if (confirm('¿Eliminar esta variante?')) {
        await eliminarVariante(target.dataset.id);
      }
    }
  });

  // Formulario
  const form = section.querySelector('#productoForm');
  form?.addEventListener('submit', async (e) => {
    e.preventDefault();
    await guardarProducto(form);
  });

  // Filtros
  const searchInput = section.querySelector('#searchProductos');
  searchInput?.addEventListener('input', debounce(() => filtrarProductos(section), 300));

  const filterStock = section.querySelector('#filterStock');
  filterStock?.addEventListener('change', () => filtrarProductos(section));

  const filterVariantes = section.querySelector('#filterVariantes');
  filterVariantes?.addEventListener('change', () => filtrarProductos(section));

  // Toggle variantes
  const tieneVariantes = section.querySelector('#tieneVariantes');
  tieneVariantes?.addEventListener('change', () => {
    refrescarVista(section);
  });

  // Inputs de stock mínimo en lista de variantes
  section.addEventListener('change', async (e) => {
    if (e.target.matches('.variante-stock-min')) {
      await actualizarStockMinimoVariante(e.target.dataset.id, parseInt(e.target.value, 10));
    } else if (e.target.matches('.variante-activa')) {
      await toggleVarianteActiva(e.target.dataset.id, e.target.checked);
    }
  });
}

function refrescarVista(section) {
  section.innerHTML = renderProductosHTML();
  setupEventListeners(section);
}

function filtrarProductos(section) {
  const search = section.querySelector('#searchProductos')?.value.toLowerCase() || '';
  const filterStock = section.querySelector('#filterStock')?.value || '';
  const filterVariantes = section.querySelector('#filterVariantes')?.value || '';

  let filtered = productosCache.filter(p => {
    if (search && !p.codigo.toLowerCase().includes(search) && !p.nombre.toLowerCase().includes(search)) {
      return false;
    }
    if (filterStock === 'bajo') {
      const stockTotal = p.tieneVariantes
        ? (p.variantes?.reduce((s, v) => s + (v.stockActual || 0), 0) || 0)
        : (p.stockActual || 0);
      const stockMinTotal = p.tieneVariantes
        ? (p.variantes?.reduce((s, v) => s + (v.stockMinimo || 0), 0) || 0)
        : (p.stockMinimo || 0);
      return stockTotal <= stockMinTotal && stockTotal > 0;
    }
    if (filterStock === 'cero') {
      const stockTotal = p.tieneVariantes
        ? (p.variantes?.reduce((s, v) => s + (v.stockActual || 0), 0) || 0)
        : (p.stockActual || 0);
      return stockTotal === 0;
    }
    if (filterStock === 'con-stock') {
      const stockTotal = p.tieneVariantes
        ? (p.variantes?.reduce((s, v) => s + (v.stockActual || 0), 0) || 0)
        : (p.stockActual || 0);
      return stockTotal > 0;
    }
    if (filterVariantes === 'con-variantes') return p.tieneVariantes;
    if (filterVariantes === 'sin-variantes') return !p.tieneVariantes;
    return true;
  });

  const tbody = section.querySelector('#productosBody');
  if (tbody) tbody.innerHTML = filtered.map(p => renderProductoRow(p)).join('');
}

async function verProducto(id) {
  try {
    const producto = await api.get(`/productos/${id}`);
    productoSeleccionado = producto;
    vistaActual = 'detalle';
    const section = document.querySelector('.screen-productos');
    if (section) refrescarVista(section);
  } catch (err) {
    showToast('Error: ' + err.message, 'error');
  }
}

async function editarProducto(id) {
  try {
    const producto = await api.get(`/productos/${id}`);
    productoSeleccionado = producto;
    vistaActual = 'editar';
    const section = document.querySelector('.screen-productos');
    if (section) refrescarVista(section);
  } catch (err) {
    showToast('Error: ' + err.message, 'error');
  }
}

async function guardarProducto(form) {
  const formData = new FormData(form);
  const tieneVariantes = formData.get('tieneVariantes') === 'on';

  // Construir objeto
  const data = {
    codigo: formData.get('codigo').trim(),
    nombre: formData.get('nombre').trim(),
    descripcion: formData.get('descripcion')?.trim() || null,
    unidad: formData.get('unidad'),
    precioLista: parseFloat(formData.get('precioLista')),
    precioCosto: parseFloat(formData.get('precioCosto')),
    tieneVariantes,
    stockMinimo: tieneVariantes ? 0 : parseInt(formData.get('stockMinimo') || 5),
    atributos: {}
  };

  if (formData.get('categoria')) data.atributos.categoria = formData.get('categoria').trim();
  if (formData.get('codigoBarras')) data.atributos.codigoBarras = formData.get('codigoBarras').trim();
  data.atributos.permiteSinStock = String(formData.get('permiteSinStock') === 'on'); // el servidor guarda atributos como texto

  // Variantes
  if (tieneVariantes) {
    const variantes = [];
    const skuInputs = form.querySelectorAll('[name="sku"]');
    skuInputs.forEach((input, index) => {
      const cell = input.closest('.variante-cell');
      if (!cell) return;

      const precioExtra = parseFloat(cell.querySelector('[name="precioExtra"]')?.value || 0);
      const stockMinimo = parseInt(cell.querySelector('[name="stockMinimo"]')?.value || 3);
      const activa = cell.querySelector('[name="activa"]')?.checked !== false;
      const varianteId = cell.dataset.varianteId;

      variantes.push({
        id: varianteId.startsWith('new-') ? null : parseInt(varianteId),
        sku: input.value.trim(),
        nombre: `${cell.dataset.talle} / ${cell.dataset.color}`,
        atributos: { talle: cell.dataset.talle, color: cell.dataset.color },
        precioExtra,
        stockMinimo,
        activa
      });
    });
    data.variantes = variantes.filter(v => v.sku);
  }

  try {
    const esEdicion = vistaActual === 'editar';
    if (esEdicion) {
      await api.put(`/productos/${productoSeleccionado.id}`, data);
      const foto = document.getElementById('fotoProducto')?.files?.[0];
      if (foto) {
        const fd = new FormData();
        fd.append('archivo', foto);
        const r = await fetch(`/api/v1/productos/${productoSeleccionado.id}/imagen`, {
          method: 'POST', headers: { Authorization: `Bearer ${getAccessToken()}` }, body: fd
        });
        if (!r.ok) throw new Error('No se pudo subir la foto');
      }
      showToast('Producto actualizado', 'success');
    } else {
      await api.post('/productos', data);
      showToast('Producto creado', 'success');
    }
    vistaActual = 'lista';
    productoSeleccionado = null;
    await cargarProductos();
    const section = document.querySelector('.screen-productos');
    if (section) refrescarVista(section);
  } catch (err) {
    showToast('Error: ' + err.message, 'error');
  }
}

async function toggleActivo(id, activo) {
  try {
    await api.patch(`/productos/${id}`, { activo });
    showToast(activo ? 'Producto activado' : 'Producto desactivado', 'success');
    await cargarProductos();
    const section = document.querySelector('.screen-productos');
    if (section) refrescarVista(section);
  } catch (err) {
    showToast('Error: ' + err.message, 'error');
  }
}

async function actualizarStockMinimoVariante(varianteId, stockMinimo) {
  try {
    await api.put(`/productos/variantes/${varianteId}`, { stockMinimo });
    showToast('Stock mínimo actualizado', 'success');
  } catch (err) {
    showToast('Error: ' + err.message, 'error');
  }
}

async function toggleVarianteActiva(varianteId, activa) {
  try {
    await api.patch(`/productos/variantes/${varianteId}`, { activa });
    showToast(activa ? 'Variante activada' : 'Variante desactivada', 'success');
  } catch (err) {
    showToast('Error: ' + err.message, 'error');
  }
}

async function eliminarVariante(varianteId) {
  try {
    await api.delete(`/productos/variantes/${varianteId}`);
    showToast('Variante eliminada', 'success');
    // Recargar detalle si estamos en vista detalle
    if (vistaActual === 'detalle' && productoSeleccionado) {
      await verProducto(productoSeleccionado.id);
    }
  } catch (err) {
    showToast('Error: ' + err.message, 'error');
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

function formatDateTime(isoString) {
  if (!isoString) return '';
  const fecha = new Date(isoString);
  return fecha.toLocaleString('es-AR', {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit'
  });
}

function debounce(fn, delay) {
  let timeoutId;
  return (...args) => {
    clearTimeout(timeoutId);
    timeoutId = setTimeout(() => fn(...args), delay);
  };
}

export default { renderProductos };