/**
 * importar.js — Pantalla de importación CSV/Excel
 * Paso "simular" que muestra errores por fila antes de "aplicar"
 */

import * as XLSX from 'xlsx';
import { api } from '../../shared/api.js';
import { navigate, showToast } from '../router.js';

let archivoActual = null;
let simulacionResultado = null;
let modoSimular = true;

/**
 * Crea la pantalla de importación
 * @param {Object|null} user - Usuario autenticado
 * @returns {HTMLElement}
 */
export async function renderImportar(user) {
  const section = document.createElement('section');
  section.className = 'screen-importar';
  section.setAttribute('aria-label', 'Importar CSV/Excel');

  section.innerHTML = `
    <header class="screen-header">
      <h1>Importar productos</h1>
      <p class="screen-subtitle">CSV o Excel con columnas: Producto, Talle, Color, Código de barras, Precio, Costo, Stock inicial, Stock mínimo</p>
    </header>

    <section class="upload-section" aria-labelledby="upload-title">
      <h2 id="upload-title" class="section-title">
        <span class="section-icon" aria-hidden="true">📁</span>
        Seleccionar archivo
      </h2>
      <div class="drop-zone" id="dropZone" role="button" tabindex="0" aria-label="Área para arrastrar archivo CSV o Excel">
        <input type="file" id="fileInput" accept=".csv,.xlsx,.xls" hidden aria-label="Seleccionar archivo">
        <span class="drop-icon" aria-hidden="true">📄</span>
        <p class="drop-text">Arrastrá un archivo <strong>CSV</strong> o <strong>Excel</strong> aquí</p>
        <p class="drop-hint">o hacé click para seleccionar</p>
        <p class="drop-formats">Formatos: .csv, .xlsx, .xls · Máx. 5 MB</p>
      </div>
      <div id="fileInfo" class="file-info hidden" aria-live="polite"></div>
    </section>

    <section class="opciones-section hidden" id="opcionesSection" aria-labelledby="opciones-title">
      <h2 id="opciones-title" class="section-title">
        <span class="section-icon" aria-hidden="true">⚙️</span>
        Opciones de importación
      </h2>
      <div class="opciones-grid">
        <div class="form-field">
          <label for="tieneEncabezado">Primera fila es encabezado</label>
          <input type="checkbox" id="tieneEncabezado" name="tieneEncabezado" checked>
        </div>
        <div class="form-field">
          <label for="actualizarExistentes">Actualizar productos existentes</label>
          <input type="checkbox" id="actualizarExistentes" name="actualizarExistentes" checked>
        </div>
        <div class="form-field">
          <label for="crearVariantes">Crear variantes por Talle/Color</label>
          <input type="checkbox" id="crearVariantes" name="crearVariantes" checked>
        </div>
        <div class="form-field">
          <label for="stockComoIngreso">Stock inicial como movimiento "Ingreso"</label>
          <input type="checkbox" id="stockComoIngreso" name="stockComoIngreso" checked>
        </div>
      </div>
    </section>

    <section class="simulacion-section hidden" id="simulacionSection" aria-labelledby="simulacion-title">
      <div class="section-header-row">
        <h2 id="simulacion-title" class="section-title">
          <span class="section-icon" aria-hidden="true">🔍</span>
          Simulación de importación
        </h2>
        <div class="simulacion-resumen" id="simulacionResumen" aria-live="polite"></div>
      </div>

      <div class="table-wrapper">
        <table class="simulacion-table" id="simulacionTable" role="table" aria-label="Resultado de simulación fila por fila">
          <thead>
            <tr>
              <th scope="col">#</th>
              <th scope="col">Producto</th>
              <th scope="col">Talle</th>
              <th scope="col">Color</th>
              <th scope="col">Código barras</th>
              <th scope="col">Precio</th>
              <th scope="col">Costo</th>
              <th scope="col">Stock ini.</th>
              <th scope="col">Stock mín.</th>
              <th scope="col">Acción</th>
              <th scope="col">Estado</th>
            </tr>
          </thead>
          <tbody id="simulacionBody"></tbody>
        </table>
      </div>

      <div class="simulacion-actions">
        <button type="button" class="btn btn-secondary btn-block" id="volverBtn">Volver a ajustar</button>
        <button type="button" class="btn btn-primary btn-block btn-lg" id="aplicarBtn" disabled>
          <span aria-hidden="true">✓</span> Aplicar importación
        </button>
      </div>
    </section>

    <section class="resultado-section hidden" id="resultadoSection" aria-labelledby="resultado-title" aria-live="polite">
      <h2 id="resultado-title" class="section-title">
        <span class="section-icon" aria-hidden="true">✅</span>
        Importación completada
      </h2>
      <div class="resultado-resumen" id="resultadoResumen"></div>
      <div class="resultado-actions">
        <button type="button" class="btn btn-primary btn-block" id="nuevaImportacionBtn">
          <span aria-hidden="true">➕</span> Nueva importación
        </button>
        <button type="button" class="btn btn-secondary btn-block" id="verProductosBtn">
          Ver productos
        </button>
      </div>
    </section>

    <div class="progress-overlay hidden" id="progressOverlay" role="status" aria-live="polite" aria-label="Procesando importación">
      <div class="progress-modal">
        <div class="spinner" aria-hidden="true"></div>
        <p id="progressText">Procesando...</p>
        <progress id="progressBar" max="100" value="0"></progress>
      </div>
    </div>
  `;

  // Event listeners
  setupEventListeners(section);

  return section;
}

function setupEventListeners(section) {
  const dropZone = section.querySelector('#dropZone');
  const fileInput = section.querySelector('#fileInput');
  const opcionesSection = section.querySelector('#opcionesSection');
  const simulacionSection = section.querySelector('#simulacionSection');
  const resultadoSection = section.querySelector('#resultadoSection');
  const tieneEncabezado = section.querySelector('#tieneEncabezado');
  const actualizarExistentes = section.querySelector('#actualizarExistentes');
  const crearVariantes = section.querySelector('#crearVariantes');
  const stockComoIngreso = section.querySelector('#stockComoIngreso');
  const volverBtn = section.querySelector('#volverBtn');
  const aplicarBtn = section.querySelector('#aplicarBtn');
  const nuevaImportacionBtn = section.querySelector('#nuevaImportacionBtn');
  const verProductosBtn = section.querySelector('#verProductosBtn');

  // Drag & drop
  dropZone?.addEventListener('click', () => fileInput?.click());
  dropZone?.addEventListener('keydown', (e) => {
    if (e.key === 'Enter' || e.key === ' ') {
      e.preventDefault();
      fileInput?.click();
    }
  });
  dropZone?.addEventListener('dragover', (e) => {
    e.preventDefault();
    dropZone.classList.add('drag-over');
  });
  dropZone?.addEventListener('dragleave', () => dropZone.classList.remove('drag-over'));
  dropZone?.addEventListener('drop', (e) => {
    e.preventDefault();
    dropZone.classList.remove('drag-over');
    if (e.dataTransfer.files.length) {
      handleFile(e.dataTransfer.files[0]);
    }
  });
  fileInput?.addEventListener('change', (e) => {
    if (e.target.files.length) {
      handleFile(e.target.files[0]);
    }
  });

  // Cambios en opciones → re-simular
  [tieneEncabezado, actualizarExistentes, crearVariantes, stockComoIngreso].forEach(el => {
    el?.addEventListener('change', () => {
      if (archivoActual) simular();
    });
  });

  // Volver a ajustar
  volverBtn?.addEventListener('click', () => {
    simulacionSection.classList.add('hidden');
    opcionesSection.classList.remove('hidden');
  });

  // Aplicar importación
  aplicarBtn?.addEventListener('click', aplicarImportacion);

  // Nueva importación
  nuevaImportacionBtn?.addEventListener('click', resetForm);

  // Ver productos
  verProductosBtn?.addEventListener('click', () => navigate('#/productos'));
}

async function handleFile(file) {
  if (!file.name.match(/\.(csv|xlsx|xls)$/i)) {
    showToast('Formato no soportado. Usá .csv, .xlsx o .xls', 'error');
    return;
  }

  if (file.size > 5 * 1024 * 1024) {
    showToast('Archivo muy grande. Máximo 5 MB', 'error');
    return;
  }

  archivoActual = file;
  showFileInfo(file);

  const fileInfo = document.querySelector('#fileInfo');
  const opcionesSection = document.querySelector('#opcionesSection');
  const simulacionSection = document.querySelector('#simulacionSection');
  const resultadoSection = document.querySelector('#resultadoSection');

  fileInfo.classList.remove('hidden');
  opcionesSection.classList.remove('hidden');
  simulacionSection.classList.add('hidden');
  resultadoSection.classList.add('hidden');

  // Auto-simular
  await simular();
}

function showFileInfo(file) {
  const fileInfo = document.querySelector('#fileInfo');
  fileInfo.innerHTML = `
    <div class="file-info-content">
      <span class="file-icon" aria-hidden="true">📄</span>
      <div class="file-details">
        <strong>${escapeHtml(file.name)}</strong>
        <small>${formatFileSize(file.size)} · ${file.type || 'CSV/Excel'}</small>
      </div>
      <button type="button" class="btn btn-ghost btn-sm" id="removeFileBtn" aria-label="Quitar archivo">✕</button>
    </div>
  `;
  fileInfo.querySelector('#removeFileBtn')?.addEventListener('click', resetForm);
}

function resetForm() {
  archivoActual = null;
  simulacionResultado = null;
  modoSimular = true;

  const fileInput = document.querySelector('#fileInput');
  const fileInfo = document.querySelector('#fileInfo');
  const opcionesSection = document.querySelector('#opcionesSection');
  const simulacionSection = document.querySelector('#simulacionSection');
  const resultadoSection = document.querySelector('#resultadoSection');

  if (fileInput) fileInput.value = '';
  fileInfo.classList.add('hidden');
  opcionesSection.classList.add('hidden');
  simulacionSection.classList.add('hidden');
  resultadoSection.classList.add('hidden');
}

async function simular() {
  if (!archivoActual) return;

  const progressOverlay = document.querySelector('#progressOverlay');
  const progressText = document.querySelector('#progressText');
  const progressBar = document.querySelector('#progressBar');
  const simulacionSection = document.querySelector('#simulacionSection');
  const opcionesSection = document.querySelector('#opcionesSection');
  const aplicarBtn = document.querySelector('#aplicarBtn');
  const simulacionResumen = document.querySelector('#simulacionResumen');
  const simulacionBody = document.querySelector('#simulacionBody');

  progressOverlay.classList.remove('hidden');
  progressText.textContent = 'Leyendo archivo...';
  progressBar.value = 10;

  try {
    // Parsear archivo
    const data = await parseFile(archivoActual);
    progressText.textContent = 'Validando filas...';
    progressBar.value = 40;

    // Preparar request de simulación
    const opciones = {
      tieneEncabezado: document.querySelector('#tieneEncabezado')?.checked ?? true,
      actualizarExistentes: document.querySelector('#actualizarExistentes')?.checked ?? true,
      crearVariantes: document.querySelector('#crearVariantes')?.checked ?? true,
      stockComoIngreso: document.querySelector('#stockComoIngreso')?.checked ?? true
    };

    const filas = data.map((row, index) => ({
      producto: row.Producto || row.producto || row.Nombre || row.nombre || '',
      talle: row.Talle || row.talle || row.Size || row.size || null,
      color: row.Color || row.color || null,
      codigoBarras: row['Código de barras'] || row['Codigo de barras'] || row['Código barras'] || row.CodigoBarras || row.codigoBarras || row.Barcode || row.barcode || null,
      precio: parseFloat(row.Precio || row.precio || row.Price || row.price || 0),
      costo: parseFloat(row.Costo || row.costo || row.Cost || row.cost || 0),
      stockInicial: parseFloat(row['Stock inicial'] || row['StockInicial'] || row.Stock || row.stock || 0),
      stockMinimo: parseFloat(row['Stock mínimo'] || row['StockMinimo'] || row.MinStock || row.minStock || 5)
    })).filter(f => f.producto);

    progressText.textContent = 'Enviando simulación al servidor...';
    progressBar.value = 70;

    // Llamar endpoint de simulación
    const resultado = await api.post('/productos/importar', {
      filas,
      opciones,
      simular: true
    });

    progressBar.value = 100;
    progressText.textContent = 'Completado';

    simulacionResultado = resultado;
    modoSimular = true;

    // Renderizar resultados
    renderSimulacion(resultado);

    opcionesSection.classList.add('hidden');
    simulacionSection.classList.remove('hidden');

    // Habilitar botón aplicar si no hay errores críticos
    const tieneErrores = resultado.filas.some(f => f.error);
    aplicarBtn.disabled = tieneErrores && resultado.filasError === resultado.totalFilas;

  } catch (err) {
    console.error('[Importar] Error en simulación:', err);
    showToast('Error en simulación: ' + err.message, 'error');
  } finally {
    setTimeout(() => progressOverlay.classList.add('hidden'), 500);
  }
}

function renderSimulacion(resultado) {
  const simulacionResumen = document.querySelector('#simulacionResumen');
  const simulacionBody = document.querySelector('#simulacionBody');

  simulacionResumen.innerHTML = `
    <span class="resumen-item ok">✅ ${resultado.filasOk} OK</span>
    <span class="resumen-item error">❌ ${resultado.filasError} errores</span>
    <span class="resumen-item total">📋 ${resultado.totalFilas} total</span>
  `;

  simulacionBody.innerHTML = resultado.filas.map((fila, index) => `
    <tr class="${fila.error ? 'fila-error' : ''}" data-index="${index}">
      <td>${index + 1}</td>
      <td>${escapeHtml(fila.productoNombre || fila.producto)}</td>
      <td>${escapeHtml(fila.talle || '—')}</td>
      <td>${escapeHtml(fila.color || '—')}</td>
      <td><code>${escapeHtml(fila.codigoBarras || '—')}</code></td>
      <td>${formatCurrency(fila.precio || 0)}</td>
      <td>${formatCurrency(fila.costo || 0)}</td>
      <td>${fila.stockInicial || 0}</td>
      <td>${fila.stockMinimo || 5}</td>
      <td><span class="accion-badge ${fila.esNuevo ? 'nuevo' : 'actualizar'}">${fila.accion || (fila.esNuevo ? 'Crear' : 'Actualizar')}</span></td>
      <td>
        ${fila.error
          ? `<span class="error-badge" title="${escapeHtml(fila.error)}">❌ Error</span>`
          : '<span class="ok-badge">✅ OK</span>'
        }
      </td>
    </tr>
  `).join('');
}

async function aplicarImportacion() {
  if (!simulacionResultado || !archivoActual) return;

  const progressOverlay = document.querySelector('#progressOverlay');
  const progressText = document.querySelector('#progressText');
  const progressBar = document.querySelector('#progressBar');
  const simulacionSection = document.querySelector('#simulacionSection');
  const resultadoSection = document.querySelector('#resultadoSection');
  const resultadoResumen = document.querySelector('#resultadoResumen');
  const aplicarBtn = document.querySelector('#aplicarBtn');

  progressOverlay.classList.remove('hidden');
  progressText.textContent = 'Aplicando importación...';
  progressBar.value = 0;
  aplicarBtn.disabled = true;

  try {
    const opciones = {
      tieneEncabezado: document.querySelector('#tieneEncabezado')?.checked ?? true,
      actualizarExistentes: document.querySelector('#actualizarExistentes')?.checked ?? true,
      crearVariantes: document.querySelector('#crearVariantes')?.checked ?? true,
      stockComoIngreso: document.querySelector('#stockComoIngreso')?.checked ?? true
    };

    const data = await parseFile(archivoActual);
    const filas = data.map(row => ({
      producto: row.Producto || row.producto || row.Nombre || row.nombre || '',
      talle: row.Talle || row.talle || row.Size || row.size || null,
      color: row.Color || row.color || null,
      codigoBarras: row['Código de barras'] || row['Codigo de barras'] || row['Código barras'] || row.CodigoBarras || row.codigoBarras || row.Barcode || row.barcode || null,
      precio: parseFloat(row.Precio || row.precio || row.Price || row.price || 0),
      costo: parseFloat(row.Costo || row.costo || row.Cost || row.cost || 0),
      stockInicial: parseFloat(row['Stock inicial'] || row['StockInicial'] || row.Stock || row.stock || 0),
      stockMinimo: parseFloat(row['Stock mínimo'] || row['StockMinimo'] || row.MinStock || row.minStock || 5)
    })).filter(f => f.producto);

    progressBar.value = 30;
    progressText.textContent = 'Enviando al servidor...';

    const resultado = await api.post('/productos/importar', {
      filas,
      opciones,
      simular: false
    });

    progressBar.value = 100;
    progressText.textContent = 'Importación completada';

    // Mostrar resultado
    renderResultado(resultado);
    simulacionSection.classList.add('hidden');
    resultadoSection.classList.remove('hidden');

    showToast(`Importación aplicada: ${resultado.filasOk} OK, ${resultado.filasError} errores`, resultado.filasError > 0 ? 'warning' : 'success');

  } catch (err) {
    console.error('[Importar] Error aplicando:', err);
    showToast('Error al aplicar: ' + err.message, 'error');
  } finally {
    setTimeout(() => progressOverlay.classList.add('hidden'), 500);
    aplicarBtn.disabled = false;
  }
}

function renderResultado(resultado) {
  const resultadoResumen = document.querySelector('#resultadoResumen');

  resultadoResumen.innerHTML = `
    <div class="resultado-grid">
      <article class="resultado-card ok">
        <span class="resultado-valor">${resultado.filasOk}</span>
        <span class="resultado-label">Productos procesados</span>
      </article>
      <article class="resultado-card ${resultado.filasError > 0 ? 'warning' : 'ok'}">
        <span class="resultado-valor">${resultado.filasError}</span>
        <span class="resultado-label">Errores</span>
      </article>
      <article class="resultado-card info">
        <span class="resultado-valor">${resultado.totalFilas}</span>
        <span class="resultado-label">Total filas</span>
      </article>
    </div>
    ${resultado.filasError > 0 ? `
      <details class="errores-detalle">
        <summary>Ver detalles de errores (${resultado.filasError})</summary>
        <ul>
          ${resultado.filas.filter(f => f.error).map(f => `
            <li><strong>Fila ${f.fila || '?'} (${escapeHtml(f.productoNombre || f.producto)}):</strong> ${escapeHtml(f.error)}</li>
          `).join('')}
        </ul>
      </details>
    ` : ''}
  `;
}

async function parseFile(file) {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = (e) => {
      try {
        const data = e.target.result;
        let workbook;

        if (file.name.endsWith('.csv')) {
          // CSV: usar XLSX para parsear consistentemente
          workbook = XLSX.read(data, { type: 'binary' });
        } else {
          // Excel
          workbook = XLSX.read(data, { type: 'array' });
        }

        const sheetName = workbook.SheetNames[0];
        const worksheet = workbook.Sheets[sheetName];
        const json = XLSX.utils.sheet_to_json(worksheet, { defval: '', raw: false });
        resolve(json);
      } catch (err) {
        reject(err);
      }
    };
    reader.onerror = () => reject(new Error('Error leyendo archivo'));

    if (file.name.endsWith('.csv')) {
      reader.readAsBinaryString(file);
    } else {
      reader.readAsArrayBuffer(file);
    }
  });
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

function formatFileSize(bytes) {
  if (bytes < 1024) return bytes + ' B';
  if (bytes < 1024 * 1024) return (bytes / 1024).toFixed(1) + ' KB';
  return (bytes / (1024 * 1024)).toFixed(1) + ' MB';
}

export default { renderImportar };