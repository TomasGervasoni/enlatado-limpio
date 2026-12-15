/**
 * reportes.js — Pantalla de reportes
 * Tablas simples: más vendidos por talle/color, stock valorizado, sin movimiento
 */

import { api } from '../../shared/api.js';
import { showToast } from '../router.js';

let reporteActual = 'top-talle-color';
let fechaDesde = new Date();
let fechaHasta = new Date();
fechaDesde.setDate(fechaDesde.getDate() - 30); // Últimos 30 días por defecto

/**
 * Crea la pantalla de reportes
 * @param {Object|null} user - Usuario autenticado
 * @returns {HTMLElement}
 */
export async function renderReportes(user) {
  const section = document.createElement('section');
  section.className = 'screen-reportes';
  section.setAttribute('aria-label', 'Reportes');

  // Cargar reporte inicial
  await cargarReporte(reporteActual);

  section.innerHTML = renderReportesHTML();

  setupEventListeners(section);

  return section;
}

function renderReportesHTML() {
  return `
    <header class="screen-header">
      <h1>Reportes</h1>
      <p class="screen-subtitle">Tablas simples para análisis de gestión</p>
    </header>

    <nav class="reportes-tabs" role="tablist" aria-label="Tipos de reportes">
      <button role="tab" class="tab-btn ${reporteActual === 'top-talle-color' ? 'active' : ''}" data-reporte="top-talle-color" aria-selected="${reporteActual === 'top-talle-color'}">
        📊 Más vendidos por talle/color
      </button>
      <button role="tab" class="tab-btn ${reporteActual === 'stock-valorizado' ? 'active' : ''}" data-reporte="stock-valorizado" aria-selected="${reporteActual === 'stock-valorizado'}">
        💰 Stock valorizado
      </button>
      <button role="tab" class="tab-btn ${reporteActual === 'sin-movimiento' ? 'active' : ''}" data-reporte="sin-movimiento" aria-selected="${reporteActual === 'sin-movimiento'}">
        📦 Productos sin movimiento
      </button>
      <button role="tab" class="tab-btn ${reporteActual === 'stock-bajo' ? 'active' : ''}" data-reporte="stock-bajo" aria-selected="${reporteActual === 'stock-bajo'}">
        ⚠️ Stock bajo mínimo
      </button>
    </nav>

    <div class="reportes-filtros" id="reportesFiltros">
      ${renderFiltros()}
    </div>

    <section class="reporte-contenido" aria-labelledby="reporteTitulo" aria-live="polite">
      <h2 id="reporteTitulo" class="section-title">${getReporteTitulo()}</h2>
      <div class="table-wrapper" id="reporteTabla">
        ${renderReporteTabla()}
      </div>
      <div class="reporte-acciones">
        <button class="btn btn-secondary" id="exportarCsvBtn">📥 Exportar CSV</button>
        <button class="btn btn-primary" id="actualizarBtn">🔄 Actualizar</button>
      </div>
    </section>
  `;
}

function renderFiltros() {
  if (reporteActual === 'top-talle-color') {
    return `
      <div class="filtros-row">
        <div class="form-field">
          <label for="fechaDesde">Desde</label>
          <input type="date" id="fechaDesde" value="${formatDateInput(fechaDesde)}">
        </div>
        <div class="form-field">
          <label for="fechaHasta">Hasta</label>
          <input type="date" id="fechaHasta" value="${formatDateInput(fechaHasta)}">
        </div>
        <div class="form-field">
          <label for="limiteTop">Límite</label>
          <input type="number" id="limiteTop" min="1" max="100" value="20">
        </div>
      </div>
    `;
  }
  if (reporteActual === 'stock-valorizado') {
    return `
      <div class="filtros-row">
        <div class="form-field">
          <label for="agruparPor">Agrupar por</label>
          <select id="agruparPor">
            <option value="producto">Producto</option>
            <option value="variante">Variante</option>
            <option value="categoria">Categoría</option>
          </select>
        </div>
        <div class="form-field">
          <label for="soloConStock">Solo con stock > 0</label>
          <input type="checkbox" id="soloConStock" checked>
        </div>
      </div>
    `;
  }
  if (reporteActual === 'sin-movimiento') {
    return `
      <div class="filtros-row">
        <div class="form-field">
          <label for="diasSinMov">Días sin movimiento</label>
          <input type="number" id="diasSinMov" min="1" max="365" value="60">
        </div>
        <div class="form-field">
          <label for="incluirVariantes">Incluir variantes</label>
          <input type="checkbox" id="incluirVariantes" checked>
        </div>
      </div>
    `;
  }
  if (reporteActual === 'stock-bajo') {
    return `
      <div class="filtros-row">
        <div class="form-field">
          <label for="incluirCero">Incluir stock = 0</label>
          <input type="checkbox" id="incluirCero" checked>
        </div>
      </div>
    `;
  }
  return '';
}

function getReporteTitulo() {
  const titulos = {
    'top-talle-color': 'Más vendidos por talle/color',
    'stock-valorizado': 'Stock valorizado (costo)',
    'sin-movimiento': 'Productos sin movimiento',
    'stock-bajo': 'Stock bajo mínimo'
  };
  return titulos[reporteActual] || 'Reporte';
}

function renderReporteTabla() {
  // Placeholder - se llena con datos reales en cargarReporte
  return '<div class="loading-state"><span class="spinner"></span> Cargando...</div>';
}

function setupEventListeners(section) {
  // Tabs
  section.querySelectorAll('.tab-btn').forEach(btn => {
    btn.addEventListener('click', async () => {
      reporteActual = btn.dataset.reporte;
      actualizarTabs(section);
      await cargarReporte(reporteActual);
    });
  });

  // Filtros - delegación
  const filtrosContainer = section.querySelector('#reportesFiltros');
  filtrosContainer?.addEventListener('change', debounce(async () => {
    await cargarReporte(reporteActual);
  }, 300));

  // Botones
  section.querySelector('#exportarCsvBtn')?.addEventListener('click', exportarCSV);
  section.querySelector('#actualizarBtn')?.addEventListener('click', () => cargarReporte(reporteActual));
}

function actualizarTabs(section) {
  section.querySelectorAll('.tab-btn').forEach(btn => {
    const active = btn.dataset.reporte === reporteActual;
    btn.classList.toggle('active', active);
    btn.setAttribute('aria-selected', active);
  });

  // Actualizar filtros
  const filtrosContainer = section.querySelector('#reportesFiltros');
  if (filtrosContainer) {
    filtrosContainer.innerHTML = renderFiltros();
  }

  // Actualizar título
  const titulo = section.querySelector('#reporteTitulo');
  if (titulo) titulo.textContent = getReporteTitulo();
}

async function cargarReporte(tipo) {
  const tablaContainer = document.querySelector('#reporteTabla');
  if (!tablaContainer) return;

  tablaContainer.innerHTML = '<div class="loading-state"><span class="spinner"></span> Cargando...</div>';

  try {
    let html = '';
    switch (tipo) {
      case 'top-talle-color':
        html = await cargarTopTalleColor();
        break;
      case 'stock-valorizado':
        html = await cargarStockValorizado();
        break;
      case 'sin-movimiento':
        html = await cargarSinMovimiento();
        break;
      case 'stock-bajo':
        html = await cargarStockBajo();
        break;
    }
    tablaContainer.innerHTML = html;
  } catch (err) {
    console.error('[Reportes] Error:', err);
    tablaContainer.innerHTML = `<div class="error-state" role="alert">
      <p>Error al cargar reporte: ${escapeHtml(err.message)}</p>
      <button class="btn btn-primary" onclick="location.reload()">Reintentar</button>
    </div>`;
  }
}

async function cargarTopTalleColor() {
  const desde = document.querySelector('#fechaDesde')?.value || formatDateInput(fechaDesde);
  const hasta = document.querySelector('#fechaHasta')?.value || formatDateInput(fechaHasta);
  const limite = parseInt(document.querySelector('#limiteTop')?.value || '20', 10);

  const response = await api.get(`/reportes/top-productos?desde=${desde}&hasta=${hasta}&limite=${limite}`);
  const data = response || [];

  // Agrupar por talle/color si hay variantes
  return renderTable({
    columns: [
      { key: 'productoNombre', header: 'Producto', type: 'text' },
      { key: 'varianteNombre', header: 'Variante', type: 'text' },
      { key: 'talle', header: 'Talle', type: 'text' },
      { key: 'color', header: 'Color', type: 'text' },
      { key: 'cantidadVendida', header: 'Cant. vendida', type: 'number' },
      { key: 'totalVendido', header: 'Total vendido', type: 'currency' }
    ],
    rows: data.map(r => ({
      productoNombre: r.productoNombre,
      varianteNombre: r.varianteNombre || '—',
      talle: r.talle || '—',
      color: r.color || '—',
      cantidadVendida: r.cantidadVendida,
      totalVendido: r.totalVendido
    }))
  });
}

async function cargarStockValorizado() {
  const response = await api.get('/reportes/stock-valorizado');
  const data = response?.productos || [];

  return renderTable({
    columns: [
      { key: 'codigo', header: 'Código', type: 'text' },
      { key: 'nombre', header: 'Producto / Variante', type: 'text' },
      { key: 'stockActual', header: 'Stock', type: 'number' },
      { key: 'precioCosto', header: 'Costo unit.', type: 'currency' },
      { key: 'valor', header: 'Valor total', type: 'currency' }
    ],
    rows: data.map(r => ({
      codigo: r.codigo,
      nombre: r.nombre,
      stockActual: r.stockActual,
      precioCosto: r.precioCosto,
      valor: r.valor
    })),
    totals: {
      valor: data.reduce((sum, r) => sum + (r.valor || 0), 0)
    }
  });
}

async function cargarSinMovimiento() {
  const dias = parseInt(document.querySelector('#diasSinMov')?.value || '60', 10);
  const incluirVariantes = document.querySelector('#incluirVariantes')?.checked !== false;

  // Usar endpoint de stock-bajo pero filtrar por último movimiento
  // Como no hay endpoint específico, simulamos con datos de productos
  const response = await api.get('/productos?pageSize=500');
  const productos = response?.data || [];

  // Filtrar productos sin ventas recientes (simplificado)
  // En producción se necesitaría endpoint dedicado
  const sinMovimiento = productos.filter(p => {
    // Placeholder: en realidad se consultaría último movimiento
    return true; // Mostrar todos por ahora
  });

  return renderTable({
    columns: [
      { key: 'codigo', header: 'Código', type: 'text' },
      { key: 'nombre', header: 'Producto', type: 'text' },
      { key: 'variante', header: 'Variante', type: 'text' },
      { key: 'stockActual', header: 'Stock actual', type: 'number' },
      { key: 'ultimaVenta', header: 'Última venta', type: 'date' },
      { key: 'diasSinMov', header: 'Días sin mov.', type: 'number' }
    ],
    rows: sinMovimiento.flatMap(p => {
      if (p.tieneVariantes && p.variantes && incluirVariantes) {
        return p.variantes.map(v => ({
          codigo: v.sku,
          nombre: p.nombre,
          variante: v.nombre,
          stockActual: v.stockActual,
          ultimaVenta: 'N/A',
          diasSinMov: 999
        }));
      }
      return [{
        codigo: p.codigo,
        nombre: p.nombre,
        variante: '—',
        stockActual: p.stockActual,
        ultimaVenta: 'N/A',
        diasSinMov: 999
      }];
    })
  });
}

async function cargarStockBajo() {
  const incluirCero = document.querySelector('#incluirCero')?.checked !== false;
  const response = await api.get('/reportes/stock-bajo');
  const data = response || [];

  return renderTable({
    columns: [
      { key: 'codigo', header: 'Código', type: 'text' },
      { key: 'nombre', header: 'Producto / Variante', type: 'text' },
      { key: 'stockActual', header: 'Stock actual', type: 'number' },
      { key: 'stockMinimo', header: 'Stock mínimo', type: 'number' },
      { key: 'unidad', header: 'Unidad', type: 'text' },
      { key: 'diferencia', header: 'Faltante', type: 'number' }
    ],
    rows: data
      .filter(r => incluirCero || (r.stockActual || 0) > 0)
      .map(r => ({
        codigo: r.codigo,
        nombre: r.nombre,
        stockActual: r.stockActual,
        stockMinimo: r.stockMinimo,
        unidad: r.unidad,
        diferencia: (r.stockMinimo || 0) - (r.stockActual || 0)
      }))
  });
}

function renderTable({ columns, rows, totals }) {
  if (rows.length === 0) {
    return '<div class="empty-state"><p>Sin datos para mostrar</p></div>';
  }

  const thead = `
    <thead>
      <tr>
        ${columns.map(c => `<th scope="col">${c.header}</th>`).join('')}
      </tr>
    </thead>
  `;

  const tbody = `
    <tbody>
      ${rows.map(row => `
        <tr>
          ${columns.map(c => {
            const value = row[c.key];
            let formatted = value ?? '—';
            if (c.type === 'currency') {
              formatted = formatCurrency(value);
            } else if (c.type === 'number' && typeof value === 'number') {
              formatted = value.toLocaleString('es-AR');
            } else if (c.type === 'date') {
              formatted = value;
            }
            return `<td${c.type === 'number' || c.type === 'currency' ? ' class="numeric"' : ''}>${escapeHtml(formatted)}</td>`;
          }).join('')}
        </tr>
      `).join('')}
    </tbody>
  `;

  const tfoot = totals ? `
    <tfoot>
      <tr>
        <td colspan="${columns.length - 1}" class="totals-label">TOTAL</td>
        <td class="totals-value numeric">${formatCurrency(totals.valor || 0)}</td>
      </tr>
    </tfoot>
  ` : '';

  return `
    <table class="reporte-table" role="table">
      ${thead}
      ${tbody}
      ${tfoot}
    </table>
  `;
}

function exportarCSV() {
  const tabla = document.querySelector('.reporte-table');
  if (!tabla) {
    showToast('No hay tabla para exportar', 'warning');
    return;
  }

  const rows = [];
  const headers = Array.from(tabla.querySelectorAll('thead th')).map(th => th.textContent);
  rows.push(headers.join(','));

  tabla.querySelectorAll('tbody tr').forEach(tr => {
    const cells = Array.from(tr.querySelectorAll('td')).map(td => {
      const text = td.textContent.trim().replace(/"/g, '""');
      return `"${text}"`;
    });
    rows.push(cells.join(','));
  });

  // Totales si existen
  tabla.querySelectorAll('tfoot tr').forEach(tr => {
    const cells = Array.from(tr.querySelectorAll('td')).map(td => {
      const text = td.textContent.trim().replace(/"/g, '""');
      return `"${text}"`;
    });
    rows.push(cells.join(','));
  });

  const csv = rows.join('\n');
  const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = `reporte-${reporteActual}-${formatDateInput(new Date())}.csv`;
  a.click();
  URL.revokeObjectURL(url);

  showToast('CSV descargado', 'success');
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

function formatDateInput(date) {
  const d = new Date(date);
  const month = String(d.getMonth() + 1).padStart(2, '0');
  const day = String(d.getDate()).padStart(2, '0');
  return `${d.getFullYear()}-${month}-${day}`;
}

function debounce(fn, delay) {
  let timeoutId;
  return (...args) => {
    clearTimeout(timeoutId);
    timeoutId = setTimeout(() => fn(...args), delay);
  };
}

export default { renderReportes };