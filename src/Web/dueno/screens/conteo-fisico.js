/**
 * conteo-fisico.js — Pantalla de conteo físico
 * Abrir sesión → escanear todo (contador por variante) → cerrar → ver diferencias → ajustar con motivo obligatorio
 */

import { api } from '../../shared/api.js';
import { navigate, showToast } from '../router.js';

let conteoActual = null;
let conteoItems = new Map(); // key: "productoId-varianteId" -> { cantidad, stockSistema, productoNombre, varianteNombre, talle, color }
let estadoConteo = 'cerrado'; // 'cerrado' | 'abierta' | 'cerrada' | 'diferencias'

/**
 * Crea la pantalla de conteo físico
 * @param {Object|null} user - Usuario autenticado
 * @returns {HTMLElement}
 */
export async function renderConteoFisico(user) {
  const section = document.createElement('section');
  section.className = 'screen-conteo';
  section.setAttribute('aria-label', 'Conteo físico');

  // Verificar si hay conteo abierto
  await cargarConteoAbierto();

  section.innerHTML = renderConteoHTML();

  setupEventListeners(section);

  return section;
}

function renderConteoHTML() {
  if (estadoConteo === 'cerrado' && !conteoActual) {
    return `
      <header class="screen-header">
        <h1>Conteo físico</h1>
        <p class="screen-subtitle">Abrí una nueva sesión de conteo para inventariar la sucursal</p>
      </header>

      <section class="conteo-estado" aria-labelledby="estado-title">
        <h2 id="estado-title" class="section-title">
          <span class="section-icon" aria-hidden="true">📋</span>
          Estado actual
        </h2>
        <div class="estado-card cerrado">
          <span class="estado-icon" aria-hidden="true">📦</span>
          <div class="estado-info">
            <strong>No hay conteo activo</strong>
            <p>Iniciá una nueva sesión para empezar a escanear</p>
          </div>
        </div>
      </section>

      <section class="acciones-section" aria-labelledby="acciones-title">
        <h2 id="acciones-title" class="section-title">
          <span class="section-icon" aria-hidden="true">🚀</span>
          Acciones
        </h2>
        <div class="acciones-grid">
          <button class="btn btn-primary btn-lg" id="nuevoConteoBtn">
            <span class="btn-icon" aria-hidden="true">➕</span>
            <span class="btn-text">Nuevo conteo físico</span>
          </button>
          <button class="btn btn-secondary btn-lg" id="verHistorialBtn">
            <span class="btn-icon" aria-hidden="true">📜</span>
            <span class="btn-text">Ver historial</span>
          </button>
        </div>
      </section>
    `;
  }

  if (estadoConteo === 'abierta') {
    return renderConteoAbierto();
  }

  if (estadoConteo === 'diferencias') {
    return renderDiferencias();
  }

  return '';
}

function renderConteoAbierto() {
  const totalItems = conteoItems.size;
  const totalCantidad = Array.from(conteoItems.values()).reduce((sum, item) => sum + item.cantidad, 0);

  return `
    <header class="screen-header">
      <h1>Conteo en curso</h1>
      <p class="screen-subtitle">Sesión #${conteoActual?.id} · ${formatDateTime(conteoActual?.fechaApertura)}</p>
    </header>

    <div class="conteo-stats" aria-live="polite">
      <div class="stat">
        <span class="stat-valor" id="statItems">${totalItems}</span>
        <span class="stat-label">Variantes</span>
      </div>
      <div class="stat">
        <span class="stat-valor" id="statTotal">${totalCantidad}</span>
        <span class="stat-label">Unidades</span>
      </div>
      <div class="stat">
        <span class="stat-valor" id="statEscaneos">${totalCantidad}</span>
        <span class="stat-label">Escaneos</span>
      </div>
    </div>

    <section class="escaner-section" aria-labelledby="escaner-title">
      <h2 id="escaner-title" class="section-title">
        <span class="section-icon" aria-hidden="true">📷</span>
        Escanear productos
      </h2>
      <div class="scan-input-row">
        <div class="form-field flex-1">
          <label for="conteoScanInput">Código de barras</label>
          <div class="input-with-btn">
            <input type="text" id="conteoScanInput" placeholder="Escaneá o escribí el código..." autocomplete="off" autofocus>
            <button type="button" class="btn btn-secondary" id="conteoScanBtn" aria-label="Abrir escáner">📷</button>
          </div>
        </div>
        <div class="form-field cantidad-field">
          <label for="conteoCantidadInput">Cantidad</label>
          <input type="number" id="conteoCantidadInput" name="cantidad" min="1" step="1" value="1" inputmode="numeric">
        </div>
        <button type="button" class="btn btn-primary btn-add" id="conteoAddBtn" aria-label="Agregar escaneo">+ Sumar</button>
      </div>
    </section>

    <section class="items-section" aria-labelledby="items-title">
      <div class="section-header-row">
        <h2 id="items-title" class="section-title">
          <span class="section-icon" aria-hidden="true">📋</span>
          Items escaneados
        </h2>
        <button type="button" class="btn btn-ghost btn-sm" id="limpiarConteoBtn" ${totalItems === 0 ? 'disabled' : ''}>Limpiar todo</button>
      </div>
      <div class="table-wrapper">
        <table class="conteo-table" role="table" aria-label="Lista de items contados">
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col">Variante</th>
              <th scope="col">Stock sistema</th>
              <th scope="col">Contado</th>
              <th scope="col">Diferencia</th>
              <th scope="col">Acciones</th>
            </tr>
          </thead>
          <tbody id="conteoBody">
            ${renderConteoRows()}
          </tbody>
        </table>
      </div>
      ${totalItems === 0 ? `
        <div class="empty-state" id="emptyConteo">
          <span class="empty-icon" aria-hidden="true">📦</span>
          <p>No hay items escaneados aún</p>
          <small>Empezá a escanear códigos de barras</small>
        </div>
      ` : ''}
    </section>

    <div class="actions-bar">
      <button type="button" class="btn btn-secondary btn-block" id="cancelarConteoBtn">
        Cancelar conteo
      </button>
      <button type="button" class="btn btn-primary btn-block btn-lg" id="cerrarConteoBtn" ${totalItems === 0 ? 'disabled' : ''}>
        <span aria-hidden="true">✓</span> Cerrar y ver diferencias
      </button>
    </div>
  `;
}

function renderConteoRows() {
  return Array.from(conteoItems.entries()).map(([key, item]) => {
    const diff = item.cantidad - item.stockSistema;
    const diffClass = diff > 0 ? 'positiva' : (diff < 0 ? 'negativa' : 'neutra');
    const diffIcon = diff > 0 ? '➕' : (diff < 0 ? '➖' : '➖');

    return `
      <tr data-key="${key}">
        <td>${escapeHtml(item.productoNombre)}</td>
        <td>${escapeHtml(item.varianteNombre || 'Única')}${item.talle || item.color ? ` (${escapeHtml([item.talle, item.color].filter(Boolean).join(' / '))})` : ''}</td>
        <td>${item.stockSistema}</td>
        <td>
          <input type="number" class="conteo-cantidad-input" value="${item.cantidad}" min="0" step="1" data-key="${key}" aria-label="Cantidad contada para ${escapeHtml(item.productoNombre)}">
        </td>
        <td class="diff-cell ${diffClass}">
          <span class="diff-value">${diffIcon} ${Math.abs(diff)}</span>
        </td>
        <td>
          <button type="button" class="btn btn-ghost btn-sm btn-remove-item" data-key="${key}" aria-label="Eliminar ${escapeHtml(item.productoNombre)}">🗑️</button>
        </td>
      </tr>
    `;
  }).join('');
}

function renderDiferencias() {
  const diferencias = Array.from(conteoItems.entries())
    .map(([key, item]) => ({ key, ...item, diferencia: item.cantidad - item.stockSistema }))
    .filter(item => item.diferencia !== 0)
    .sort((a, b) => Math.abs(b.diferencia) - Math.abs(a.diferencia));

  const totalDiferencias = diferencias.length;
  const totalFaltante = diferencias.filter(d => d.diferencia < 0).reduce((sum, d) => sum + Math.abs(d.diferencia), 0);
  const totalSobrante = diferencias.filter(d => d.diferencia > 0).reduce((sum, d) => sum + d.diferencia, 0);

  return `
    <header class="screen-header">
      <h1>Diferencias de conteo</h1>
      <p class="screen-subtitle">Sesión #${conteoActual?.id} · ${formatDateTime(conteoActual?.fechaCierre)}</p>
    </header>

    <div class="conteo-stats diferencias-stats" aria-live="polite">
      <div class="stat warning">
        <span class="stat-valor">${totalDiferencias}</span>
        <span class="stat-label">Variantes con diff</span>
      </div>
      <div class="stat error">
        <span class="stat-valor">${totalFaltante}</span>
        <span class="stat-label">Unidades faltantes</span>
      </div>
      <div class="stat success">
        <span class="stat-valor">${totalSobrante}</span>
        <span class="stat-label">Unidades sobrantes</span>
      </div>
    </div>

    <section class="diferencias-section" aria-labelledby="diff-title">
      <h2 id="diff-title" class="section-title">
        <span class="section-icon" aria-hidden="true">⚖️</span>
        Diferencias detectadas
      </h2>

      ${diferencias.length === 0 ? `
        <div class="empty-state success">
          <span class="empty-icon" aria-hidden="true">✅</span>
          <p>¡Sin diferencias!</p>
          <small>El conteo coincide exactamente con el stock del sistema</small>
        </div>
      ` : `
        <div class="table-wrapper">
          <table class="diferencias-table" role="table" aria-label="Diferencias para ajustar">
            <thead>
              <tr>
                <th scope="col">Producto</th>
                <th scope="col">Variante</th>
                <th scope="col">Sistema</th>
                <th scope="col">Contado</th>
                <th scope="col">Diferencia</th>
                <th scope="col">Motivo <span class="required" aria-hidden="true">*</span></th>
                <th scope="col">Acción</th>
              </tr>
            </thead>
            <tbody id="diferenciasBody">
              ${diferencias.map(item => `
                <tr data-key="${item.key}" class="${item.diferencia > 0 ? 'sobrante' : 'faltante'}">
                  <td>${escapeHtml(item.productoNombre)}</td>
                  <td>${escapeHtml(item.varianteNombre || 'Única')}${item.talle || item.color ? ` (${escapeHtml([item.talle, item.color].filter(Boolean).join(' / '))})` : ''}</td>
                  <td>${item.stockSistema}</td>
                  <td>${item.cantidad}</td>
                  <td class="diff-cell ${item.diferencia > 0 ? 'positiva' : 'negativa'}">
                    <span class="diff-value">${item.diferencia > 0 ? '➕' : '➖'} ${Math.abs(item.diferencia)}</span>
                  </td>
                  <td>
                    <select class="motivo-select" data-key="${item.key}" required aria-label="Motivo del ajuste para ${escapeHtml(item.productoNombre)}">
                      <option value="">— Seleccionar motivo —</option>
                      <option value="InventarioInicial">Inventario inicial</option>
                      <option value="RecepcionCompra">Recepción compra</option>
                      <option value="DevolucionCliente">Devolución cliente</option>
                      <option value="AjusteManual">Ajuste manual</option>
                      <option value="Merma">Merma</option>
                      <option value="TransferenciaEntrada">Transferencia entrada</option>
                      <option value="TransferenciaSalida">Transferencia salida</option>
                    </select>
                  </td>
                  <td>
                    <button type="button" class="btn btn-primary btn-sm btn-aplicar-ajuste" data-key="${item.key}" disabled>
                      Aplicar
                    </button>
                  </td>
                </tr>
              `).join('')}
            </tbody>
          </table>
        </div>
      `}
    </section>

    <div class="actions-bar">
      <button type="button" class="btn btn-secondary btn-block" id="volverConteoBtn">
        Volver al conteo
      </button>
      <button type="button" class="btn btn-primary btn-block btn-lg" id="aplicarTodosBtn" ${diferencias.length === 0 ? 'disabled' : ''}>
        <span aria-hidden="true">✓</span> Aplicar todos los ajustes
      </button>
    </div>
  `;
}

async function cargarConteoAbierto() {
  try {
    const response = await api.get('/conteo-fisico/abierto');
    if (response) {
      conteoActual = response;
      estadoConteo = response.estado === 'Abierta' ? 'abierta' : 'diferencias';

      if (response.items && response.items.length > 0) {
        conteoItems.clear();
        response.items.forEach(item => {
          const key = `${item.productoId}-${item.varianteId || '0'}`;
          conteoItems.set(key, {
            cantidad: item.cantidadContada,
            stockSistema: item.stockSistema,
            productoNombre: item.productoNombre,
            varianteNombre: item.varianteNombre,
            talle: item.talle,
            color: item.color,
            productoId: item.productoId,
            varianteId: item.varianteId
          });
        });
      }
    } else {
      conteoActual = null;
      estadoConteo = 'cerrado';
      conteoItems.clear();
    }
  } catch (err) {
    console.warn('[Conteo] Error cargando conteo abierto:', err);
    conteoActual = null;
    estadoConteo = 'cerrado';
    conteoItems.clear();
  }
}

function setupEventListeners(section) {
  // Eventos según el estado
  if (estadoConteo === 'cerrado') {
    section.querySelector('#nuevoConteoBtn')?.addEventListener('click', nuevoConteo);
    section.querySelector('#verHistorialBtn')?.addEventListener('click', () => navigate('#/conteo-historial'));
  } else if (estadoConteo === 'abierta') {
    setupConteoAbiertoListeners(section);
  } else if (estadoConteo === 'diferencias') {
    setupDiferenciasListeners(section);
  }
}

function setupConteoAbiertoListeners(section) {
  const scanInput = section.querySelector('#conteoScanInput');
  const cantidadInput = section.querySelector('#conteoCantidadInput');
  const scanBtn = section.querySelector('#conteoScanBtn');
  const addBtn = section.querySelector('#conteoAddBtn');
  const conteoBody = section.querySelector('#conteoBody');
  const emptyConteo = section.querySelector('#emptyConteo');
  const limpiarBtn = section.querySelector('#limpiarConteoBtn');
  const cancelarBtn = section.querySelector('#cancelarConteoBtn');
  const cerrarBtn = section.querySelector('#cerrarConteoBtn');

  // Enter en input de escaneo
  scanInput?.addEventListener('keydown', (e) => {
    if (e.key === 'Enter') {
      e.preventDefault();
      agregarEscaneo();
    }
  });

  // Botón escanear → navegar a pantalla de escaneo
  scanBtn?.addEventListener('click', () => {
    sessionStorage.setItem('conteoItems', JSON.stringify(Array.from(conteoItems.entries())));
    navigate('#/escanear');
  });

  // Agregar escaneo
  addBtn?.addEventListener('click', agregarEscaneo);

  // Delegación para inputs de cantidad y botones eliminar
  conteoBody?.addEventListener('change', (e) => {
    if (e.target.matches('.conteo-cantidad-input')) {
      const key = e.target.dataset.key;
      const cantidad = parseInt(e.target.value, 10) || 0;
      actualizarCantidad(key, cantidad);
    }
  });

  conteoBody?.addEventListener('click', (e) => {
    if (e.target.closest('.btn-remove-item')) {
      const key = e.target.closest('.btn-remove-item').dataset.key;
      eliminarItem(key);
    }
  });

  // Limpiar todo
  limpiarBtn?.addEventListener('click', () => {
    if (confirm('¿Eliminar todos los escaneos?')) {
      conteoItems.clear();
      actualizarVistaConteo();
    }
  });

  // Cancelar conteo
  cancelarBtn?.addEventListener('click', async () => {
    if (confirm('¿Cancelar el conteo? Se perderán todos los escaneos.')) {
      try {
        await api.post(`/conteo-fisico/${conteoActual.id}/cancelar`);
        showToast('Conteo cancelado', 'info');
        location.reload();
      } catch (err) {
        showToast('Error: ' + err.message, 'error');
      }
    }
  });

  // Cerrar conteo → ver diferencias
  cerrarBtn?.addEventListener('click', cerrarConteo);

  // Cargar items guardados al volver de escanear
  loadSavedConteoItems();
}

function setupDiferenciasListeners(section) {
  const diferenciasBody = section.querySelector('#diferenciasBody');
  const volverBtn = section.querySelector('#volverConteoBtn');
  const aplicarTodosBtn = section.querySelector('#aplicarTodosBtn');

  // Cambio en select de motivo
  diferenciasBody?.addEventListener('change', (e) => {
    if (e.target.matches('.motivo-select')) {
      const key = e.target.dataset.key;
      const btnAplicar = section.querySelector(`.btn-aplicar-ajuste[data-key="${key}"]`);
      btnAplicar.disabled = !e.target.value;
    }
  });

  // Aplicar ajuste individual
  diferenciasBody?.addEventListener('click', async (e) => {
    if (e.target.closest('.btn-aplicar-ajuste')) {
      const key = e.target.closest('.btn-aplicar-ajuste').dataset.key;
      await aplicarAjusteIndividual(key);
    }
  });

  // Volver al conteo
  volverBtn?.addEventListener('click', async () => {
    // Reabrir conteo (cambiar estado a Abierta)
    try {
      await api.post(`/conteo-fisico/${conteoActual.id}/reabrir`);
      showToast('Conteo reabierto', 'info');
      location.reload();
    } catch (err) {
      showToast('Error: ' + err.message, 'error');
    }
  });

  // Aplicar todos
  aplicarTodosBtn?.addEventListener('click', aplicarTodosAjustes);
}

async function agregarEscaneo() {
  const scanInput = document.querySelector('#conteoScanInput');
  const cantidadInput = document.querySelector('#conteoCantidadInput');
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

  try {
    // Buscar producto por código
    const result = await api.get(`/scan/${encodeURIComponent(codigo)}`);

    if (result.tipo === 'Desconocido') {
      showToast('Código no encontrado en catálogo', 'warning');
      return;
    }

    const key = `${result.productoId}-${result.varianteId || '0'}`;
    const existing = conteoItems.get(key);
    const stockSistema = result.stockActual || 0;

    if (existing) {
      existing.cantidad += cantidad;
    } else {
      conteoItems.set(key, {
        cantidad,
        stockSistema,
        productoNombre: result.productoNombre,
        varianteNombre: result.varianteNombre,
        talle: result.talle,
        color: result.color,
        productoId: result.productoId,
        varianteId: result.varianteId
      });
    }

    scanInput.value = '';
    cantidadInput.value = '1';
    scanInput.focus();
    actualizarVistaConteo();
    showToast(`Sumado: ${result.productoNombre} ${result.varianteNombre || ''} (+${cantidad})`, 'success');

  } catch (err) {
    showToast('Error: ' + err.message, 'error');
  }
}

function actualizarCantidad(key, cantidad) {
  const item = conteoItems.get(key);
  if (item) {
    item.cantidad = Math.max(0, cantidad);
    actualizarVistaConteo();
  }
}

function eliminarItem(key) {
  conteoItems.delete(key);
  actualizarVistaConteo();
}

function actualizarVistaConteo() {
  const conteoBody = document.querySelector('#conteoBody');
  const emptyConteo = document.querySelector('#emptyConteo');
  const statItems = document.querySelector('#statItems');
  const statTotal = document.querySelector('#statTotal');
  const statEscaneos = document.querySelector('#statEscaneos');
  const limpiarBtn = document.querySelector('#limpiarConteoBtn');
  const cerrarBtn = document.querySelector('#cerrarConteoBtn');

  if (conteoBody) conteoBody.innerHTML = renderConteoRows();
  if (emptyConteo) emptyConteo.style.display = conteoItems.size === 0 ? 'flex' : 'none';

  const totalItems = conteoItems.size;
  const totalCantidad = Array.from(conteoItems.values()).reduce((sum, item) => sum + item.cantidad, 0);

  if (statItems) statItems.textContent = totalItems;
  if (statTotal) statTotal.textContent = totalCantidad;
  if (statEscaneos) statEscaneos.textContent = totalCantidad;
  if (limpiarBtn) limpiarBtn.disabled = totalItems === 0;
  if (cerrarBtn) cerrarBtn.disabled = totalItems === 0;
}

function loadSavedConteoItems() {
  const saved = sessionStorage.getItem('conteoItems');
  if (saved) {
    try {
      const items = JSON.parse(saved);
      conteoItems = new Map(items);
      actualizarVistaConteo();
    } catch (err) {
      console.warn('[Conteo] Error restaurando items:', err);
    }
    sessionStorage.removeItem('conteoItems');
  }
}

async function cerrarConteo() {
  try {
    // Enviar snapshot del stock actual + items contados
    const stockSnapshot = Array.from(conteoItems.entries()).map(([key, item]) => ({
      productoId: item.productoId,
      varianteId: item.varianteId,
      stockSistema: item.stockSistema
    }));

    await api.post(`/conteo-fisico/${conteoActual.id}/cerrar`, {
      stockSnapshot,
      items: Array.from(conteoItems.entries()).map(([key, item]) => ({
        productoId: item.productoId,
        varianteId: item.varianteId,
        cantidadContada: item.cantidad
      }))
    });

    showToast('Conteo cerrado. Calculando diferencias...', 'success');
    location.reload(); // Recargar para ver diferencias

  } catch (err) {
    showToast('Error al cerrar: ' + err.message, 'error');
  }
}

async function aplicarAjusteIndividual(key) {
  const item = conteoItems.get(key);
  const select = document.querySelector(`.motivo-select[data-key="${key}"]`);
  const motivo = select?.value;

  if (!motivo) {
    showToast('Seleccioná un motivo', 'warning');
    return;
  }

  const btn = document.querySelector(`.btn-aplicar-ajuste[data-key="${key}"]`);
  btn.disabled = true;
  btn.textContent = 'Aplicando...';

  try {
    await api.post('/productos/ajuste-stock', {
      productoId: item.productoId,
      varianteId: item.varianteId,
      cantidad: item.diferencia, // Positivo = sobra (ingreso), Negativo = falta (salida)
      motivo
    });

    showToast(`Ajuste aplicado: ${item.productoNombre}`, 'success');
    // Remover de la lista visual
    const row = document.querySelector(`tr[data-key="${key}"]`);
    row?.classList.add('aplicado');
    row?.querySelector('.btn-aplicar-ajuste')?.remove();

  } catch (err) {
    showToast('Error: ' + err.message, 'error');
    btn.disabled = false;
    btn.textContent = 'Aplicar';
  }
}

async function aplicarTodosAjustes() {
  const selects = document.querySelectorAll('.motivo-select');
  const itemsSinMotivo = Array.from(selects).filter(s => !s.value);

  if (itemsSinMotivo.length > 0) {
    showToast(`Falta motivo en ${itemsSinMotivo.length} item${itemsSinMotivo.length !== 1 ? 's' : ''}`, 'warning');
    itemsSinMotivo[0].focus();
    return;
  }

  const btn = document.querySelector('#aplicarTodosBtn');
  btn.disabled = true;
  btn.innerHTML = '<span class="spinner" aria-hidden="true"></span> Aplicando...';

  try {
    const ajustes = Array.from(conteoItems.entries())
      .filter(([key, item]) => item.diferencia !== 0)
      .map(([key, item]) => {
        const motivo = document.querySelector(`.motivo-select[data-key="${key}"]`)?.value;
        return {
          productoId: item.productoId,
          varianteId: item.varianteId,
          cantidad: item.diferencia,
          motivo
        };
      });

    // Aplicar en lote (endpoint que acepta múltiples ajustes)
    for (const ajuste of ajustes) {
      await api.post('/productos/ajuste-stock', ajuste);
    }

    showToast(`${ajustes.length} ajustes aplicados correctamente`, 'success');
    location.reload();

  } catch (err) {
    showToast('Error: ' + err.message, 'error');
    btn.disabled = false;
    btn.innerHTML = '<span aria-hidden="true">✓</span> Aplicar todos los ajustes';
  }
}

async function nuevoConteo() {
  try {
    const result = await api.post('/conteo-fisico', {
      observaciones: 'Conteo iniciado desde app Dueño'
    });
    showToast('Conteo iniciado', 'success');
    location.reload();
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

export default { renderConteoFisico };