/**
 * venta.js — Pantalla de Venta (POS) con lector de código de barras USB/Bluetooth
 * 
 * FUNCIONAMIENTO DEL ESCÁNER:
 * - Los lectores USB/Bluetooth funcionan como TECLADO (HID)
 * - "Escriben" el código muy rápido y terminan con Enter
 * - Detectamos ráfaga de teclas: tiempo entre teclas < umbral configurable = escaneo
 * - Tipeo humano tiene pausas > umbral entre teclas
 * 
 * FLUJO:
 * 1. Campo de escaneo con foco permanente
 * 2. Detectar escaneo (ráfaga + Enter)
 * 3. Llamar GET /api/v1/scan/{codigo}
 * 4. Según respuesta:
 *    - Variante: suma al carrito (talle/color/precio/stock)
 *    - Balanza: agrega con peso/importe del código
 *    - Desconocido: aviso visible + sonido
 * 5. Carrito editable (cantidades, quitar), total
 * 6. Medio de pago (Efectivo/MP/Otros según backend)
 * 7. Confirmar venta (POST /api/v1/ventas)
 * 8. Mensaje claro si no hay stock
 * 
 * REFERENCIAS:
 * - KeyboardEvent: https://developer.mozilla.org/en-US/docs/Web/API/KeyboardEvent
 * - Barcode scanner HID: https://www.gs1.org/standards/barcodes
 * - Fetch API: https://developer.mozilla.org/en-US/docs/Web/API/Fetch_API
 */

import { api } from '../shared/api.js';
import { escapeHtml } from './main.js';

/**
 * Configuración del detector de escaneo
 * @typedef {Object} ScanConfig
 * @property {number} keyIntervalThreshold - Umbral ms entre teclas para considerar ráfaga (default 50ms)
 * @property {number} minCodeLength - Longitud mínima de código válido (default 8)
 * @property {number} maxCodeLength - Longitud máxima de código válido (default 20)
 */
const SCAN_CONFIG = {
  keyIntervalThreshold: 50,  // ms entre teclas: < 50ms = escáner, > 50ms = humano
  minCodeLength: 8,
  maxCodeLength: 20
};

/**
 * Estado de la pantalla de venta
 * @typedef {Object} VentaState
 * @property {Array<Object>} carrito - Items del carrito
 * @property {string} modoPago - Medio de pago seleccionado
 * @property {boolean} procesando - Si hay request en curso
 */
let ventaState = {
  carrito: [],
  modoPago: 'Efectivo',
  procesando: false
};

/**
 * Buffer para detectar ráfaga de teclas del escáner
 * @type {Object}
 */
const scanBuffer = {
  chars: [],
  lastKeyTime: 0,
  timeoutId: null
};

/**
 * Elementos DOM cacheados
 * @type {Object}
 */
const elements = {};

/**
 * Inicializa la pantalla de venta
 * @param {HTMLElement} container - Contenedor donde montar la pantalla
 * @param {Object} user - Usuario autenticado
 */
export function initVenta(container, user) {
  // Renderizar HTML
  container.innerHTML = getVentaHTML(user);
  
  // Cachear elementos
  cacheElements(container);
  
  // Configurar event listeners
  setupEventListeners();
  
  // Foco en campo de escaneo
  focusScanInput();
  
  // Actualizar UI inicial
  renderCarrito();
  updateTotal();
}

/**
 * Genera el HTML de la pantalla de venta
 * @param {Object} user - Usuario autenticado
 * @returns {string}
 */
function getVentaHTML(user) {
  return `
    <section class="venta-screen" aria-label="Punto de venta">
      <header class="venta-header">
        <h1>Nueva Venta</h1>
        <div class="venta-header-actions">
          <span class="venta-user" aria-label="Vendedor">${escapeHtml(user?.nombreCompleto || user?.email || 'Usuario')}</span>
          <button type="button" class="btn btn-ghost" id="btnNuevaVenta" aria-label="Nueva venta (limpiar carrito)">
            <span aria-hidden="true">➕</span> Nueva
          </button>
        </div>
      </header>
      
      <div class="venta-layout">
        <!-- Panel izquierdo: Escaneo + Carrito -->
        <div class="venta-panel venta-panel--main">
          <!-- Campo de escaneo con foco permanente -->
          <div class="scan-section" role="search" aria-label="Escaneo de código de barras">
            <label for="scanInput" class="visually-hidden">Código de barras (escaneá o escribí)</label>
            <div class="scan-input-wrapper">
              <input 
                type="text" 
                id="scanInput" 
                class="scan-input" 
                autocomplete="off"
                autocorrect="off"
                autocapitalize="off"
                spellcheck="false"
                placeholder="Escaneá un código de barras..."
                aria-describedby="scanHelp"
                data-scan-target="true"
              >
              <span class="scan-indicator" aria-hidden="true" id="scanIndicator">
                <span class="scan-dot"></span> Listo para escanear
              </span>
            </div>
            <p id="scanHelp" class="scan-help">El lector funciona como teclado: escaneá y se agrega solo. También podés escribir el código y presionar Enter.</p>
            <div class="scan-feedback" id="scanFeedback" role="status" aria-live="polite" hidden></div>
          </div>
          
          <!-- Carrito -->
          <div class="carrito-section" aria-label="Carrito de venta">
            <div class="carrito-header">
              <h2>Carrito (<span id="carritoCount">0</span>)</h2>
              <button type="button" class="btn btn-secondary btn-sm" id="btnLimpiarCarrito" aria-label="Vaciar carrito" disabled>
                Vaciar
              </button>
            </div>
            
            <div class="carrito-lista" id="carritoLista" role="list" aria-label="Items del carrito">
              <!-- Items se renderizan dinámicamente -->
            </div>
            
            <div class="carrito-empty" id="carritoEmpty" hidden>
              <p>Carrito vacío. Escaneá el primer producto.</p>
            </div>
            
            <!-- Totales y pago -->
            <div class="carrito-totales" id="carritoTotales" hidden>
              <div class="totales-grid">
                <div class="totales-subtotal">
                  <span class="totales-label">Subtotal</span>
                  <span class="totales-valor" id="subtotalValor">$0,00</span>
                </div>
                <div class="totales-descuento">
                  <span class="totales-label">Descuento</span>
                  <span class="totales-valor" id="descuentoValor">$0,00</span>
                </div>
                <div class="totales-total">
                  <span class="totales-label">Total</span>
                  <span class="totales-valor totales-valor--total" id="totalValor">$0,00</span>
                </div>
              </div>
              
              <fieldset class="pago-fieldset">
                <legend>Medio de pago</legend>
                <div class="pago-opciones" role="radiogroup" aria-label="Seleccioná medio de pago" id="pagoOpciones">
                  <!-- Se llena dinámicamente según medios permitidos -->
                </div>
              </fieldset>
              
              <div class="carrito-acciones">
                <button type="button" class="btn btn-primary btn-lg" id="btnConfirmarVenta" aria-label="Confirmar y cobrar venta" disabled>
                  <span aria-hidden="true">💰</span> Cobrar
                </button>
              </div>
            </div>
          </div>
        </div>
        
        <!-- Panel derecho: Info / Ayuda -->
        <aside class="venta-panel venta-panel--side" aria-label="Información y ayuda">
          <div class="info-card">
            <h3>Atajos</h3>
            <ul class="atajos-lista">
              <li><kbd>F1</kbd> <span>Ayuda</span></li>
              <li><kbd>F2</kbd> <span>Cambiar medio de pago</span></li>
              <li><kbd>F3</kbd> <span>Buscar producto</span></li>
              <li><kbd>Esc</kbd> <span>Limpiar campo escaneo</span></li>
              <li><kbd>Enter</kbd> <span>Confirmar venta (con carrito)</span></li>
              <li><kbd>Supr</kbd> <span>Quitar item seleccionado</span></li>
            </ul>
          </div>
          
          <div class="info-card">
            <h3>Estados de escaneo</h3>
            <ul class="estados-lista">
              <li><span class="estado-dot estado-dot--ready" aria-hidden="true"></span> Listo para escanear</li>
              <li><span class="estado-dot estado-dot--scanning" aria-hidden="true"></span> Procesando código...</li>
              <li><span class="estado-dot estado-dot--success" aria-hidden="true"></span> Agregado al carrito</li>
              <li><span class="estado-dot estado-dot--error" aria-hidden="true"></span> Código no encontrado</li>
              <li><span class="estado-dot estado-dot--stock" aria-hidden="true"></span> Sin stock disponible</li>
            </ul>
          </div>
          
          <div class="info-card">
            <h3>Medios de pago</h3>
            <p class="info-text">Los medios disponibles dependen de la configuración del backend. Típicamente:</p>
            <ul class="medios-lista">
              <li>💵 Efectivo</li>
              <li>📱 Mercado Pago</li>
              <li>💳 Tarjeta Débito/Crédito</li>
              <li>🏦 Transferencia</li>
              <li>📋 Cuenta Corriente</li>
            </ul>
          </div>
        </aside>
      </div>
    </section>
  `;
}

/**
 * Cachea referencias a elementos DOM
 * @param {HTMLElement} container 
 */
function cacheElements(container) {
  elements.scanInput = container.querySelector('#scanInput');
  elements.scanIndicator = container.querySelector('#scanIndicator');
  elements.scanFeedback = container.querySelector('#scanFeedback');
  elements.carritoLista = container.querySelector('#carritoLista');
  elements.carritoEmpty = container.querySelector('#carritoEmpty');
  elements.carritoTotales = container.querySelector('#carritoTotales');
  elements.carritoCount = container.querySelector('#carritoCount');
  elements.subtotalValor = container.querySelector('#subtotalValor');
  elements.descuentoValor = container.querySelector('#descuentoValor');
  elements.totalValor = container.querySelector('#totalValor');
  elements.pagoOpciones = container.querySelector('#pagoOpciones');
  elements.btnConfirmarVenta = container.querySelector('#btnConfirmarVenta');
  elements.btnLimpiarCarrito = container.querySelector('#btnLimpiarCarrito');
  elements.btnNuevaVenta = container.querySelector('#btnNuevaVenta');
}

/**
 * Configura event listeners
 */
function setupEventListeners() {
  // Campo de escaneo: detectar ráfaga de teclas (escáner) vs tipeo humano
  elements.scanInput.addEventListener('keydown', handleScanKeydown);
  elements.scanInput.addEventListener('input', handleScanInput);
  
  // Botones
  elements.btnConfirmarVenta.addEventListener('click', confirmarVenta);
  elements.btnLimpiarCarrito.addEventListener('click', limpiarCarrito);
  elements.btnNuevaVenta.addEventListener('click', nuevaVenta);
  
  // Delegación para botones del carrito (cantidad +/-, quitar)
  elements.carritoLista.addEventListener('click', handleCarritoClick);
  elements.carritoLista.addEventListener('change', handleCarritoChange);
  
  // Delegación para opciones de pago
  elements.pagoOpciones.addEventListener('change', handlePagoChange);
  
  // Atajos de teclado globales
  document.addEventListener('keydown', handleGlobalKeydown);
  
  // Mantener foco en campo de escaneo
  document.addEventListener('click', maintainScanFocus);
  elements.scanInput.addEventListener('blur', () => {
    // Re-enfocar tras breve delay (permite clicks en botones del carrito)
    setTimeout(() => focusScanInput(), 100);
  });
}

/**
 * Maneja keydown en campo de escaneo - detecta ráfaga de escáner
 * @param {KeyboardEvent} e 
 */
function handleScanKeydown(e) {
  const now = performance.now();
  const key = e.key;
  
  // Enter = fin de escaneo o envío manual
  if (key === 'Enter') {
    e.preventDefault();
    const codigo = scanBuffer.chars.join('').trim();
    scanBuffer.chars = [];
    
    if (codigo.length >= SCAN_CONFIG.minCodeLength && codigo.length <= SCAN_CONFIG.maxCodeLength) {
      procesarEscaneo(codigo);
    } else if (codigo.length > 0) {
      showScanFeedback('Código muy corto o largo', 'error');
      playSound('error');
    }
    return;
  }
  
  // Escape = limpiar buffer
  if (key === 'Escape') {
    scanBuffer.chars = [];
    updateScanIndicator('ready', 'Listo para escanear');
    return;
  }
  
  // Solo procesar caracteres imprimibles (letras, números, símbolos)
  if (key.length === 1 && !e.ctrlKey && !e.metaKey && !e.altKey) {
    const timeSinceLastKey = now - scanBuffer.lastKeyTime;
    
    // Si es la primera tecla o pasó mucho tiempo -> tipeo humano, resetear buffer
    if (scanBuffer.chars.length === 0 || timeSinceLastKey > SCAN_CONFIG.keyIntervalThreshold * 3) {
      scanBuffer.chars = [key];
    } else {
      // Ráfaga rápida: agregar al buffer
      scanBuffer.chars.push(key);
    }
    
    scanBuffer.lastKeyTime = now;
    
    // Actualizar indicador visual
    if (scanBuffer.chars.length > 1) {
      updateScanIndicator('scanning', `Escaneando... (${scanBuffer.chars.length} chars)`);
    }
    
    // Auto-limpiar buffer si pasa tiempo sin tecla (timeout de seguridad)
    clearTimeout(scanBuffer.timeoutId);
    scanBuffer.timeoutId = setTimeout(() => {
      scanBuffer.chars = [];
      updateScanIndicator('ready', 'Listo para escanear');
    }, 500);
  }
}

/**
 * Maneja input en campo de escaneo (fallback para paste, etc.)
 * @param {Event} e 
 */
function handleScanInput(e) {
  // Si el usuario pega o escribe lento, el keydown ya lo manejó
  // Este evento sirve como respaldo
  const value = e.target.value;
  if (value.endsWith('\n') || value.endsWith('\r')) {
    // Ya lo procesa keydown con Enter
    e.target.value = '';
  }
}

/**
 * Procesa un código escaneado llamando al backend
 * @param {string} codigo 
 */
async function procesarEscaneo(codigo) {
  updateScanIndicator('scanning', 'Consultando código...');
  elements.scanInput.disabled = true;
  elements.btnConfirmarVenta.disabled = true;
  
  try {
    const result = await api.get(`/scan/${encodeURIComponent(codigo)}`);
    handleScanResult(result);
  } catch (err) {
    // Error 404 = código no encontrado (ScanType.Desconocido)
    if (err.status === 404) {
      handleScanResult({ 
        Tipo: 'Desconocido', 
        ErrorMessage: err.message || 'Código no encontrado en esta sucursal',
        CodigoBarras: codigo
      });
    } else {
      showScanFeedback(`Error: ${err.message}`, 'error');
      playSound('error');
      updateScanIndicator('error', 'Error de conexión');
    }
  } finally {
    elements.scanInput.disabled = false;
    elements.scanInput.value = '';
    focusScanInput();
  }
}

/**
 * Maneja el resultado del escaneo según el tipo
 * @param {Object} result - ScanResult del backend
 */
function handleScanResult(result) {
  switch (result.Tipo) {
    case 'Variante':
      agregarAlCarrito({
        tipo: 'variante',
        productoId: result.ProductoId,
        productoNombre: result.ProductoNombre,
        varianteId: result.VarianteId,
        varianteNombre: result.VarianteNombre,
        talle: result.Talle,
        color: result.Color,
        precio: result.PrecioFinal,
        stock: result.StockActual,
        unidad: result.Unidad,
        codigoBarras: result.CodigoBarras,
        cantidad: 1
      });
      showScanFeedback(`✅ ${result.ProductoNombre} ${result.Talle ? `/ ${result.Talle}` : ''} ${result.Color ? `/ ${result.Color}` : ''} — $${formatCurrency(result.PrecioFinal)}`, 'success');
      playSound('success');
      updateScanIndicator('success', 'Agregado al carrito');
      break;
      
    case 'Producto':
      agregarAlCarrito({
        tipo: 'producto',
        productoId: result.ProductoId,
        productoNombre: result.ProductoNombre,
        varianteId: null,
        varianteNombre: null,
        talle: null,
        color: null,
        precio: result.PrecioFinal,
        stock: result.StockActual,
        unidad: result.Unidad,
        codigoBarras: result.CodigoBarras,
        cantidad: 1
      });
      showScanFeedback(`✅ ${result.ProductoNombre} — $${formatCurrency(result.PrecioFinal)}`, 'success');
      playSound('success');
      updateScanIndicator('success', 'Agregado al carrito');
      break;
      
    case 'Balanza':
      // Producto pesado: viene con cantidadKg o importe ya calculado
      const cantidad = result.CantidadKg || 1;
      const importe = result.Importe || (result.PrecioFinal * cantidad);
      agregarAlCarrito({
        tipo: 'balanza',
        productoId: result.ProductoId,
        productoNombre: result.ProductoNombre,
        varianteId: null,
        varianteNombre: null,
        talle: null,
        color: null,
        precio: result.PrecioFinal,
        stock: result.StockActual,
        unidad: result.Unidad,
        codigoBarras: result.CodigoBarras,
        cantidad: cantidad,
        importeForzado: importe,
        esBalanza: true
      });
      showScanFeedback(`⚖️ ${result.ProductoNombre} — ${formatWeight(cantidad)} = $${formatCurrency(importe)}`, 'success');
      playSound('success');
      updateScanIndicator('success', 'Agregado (balanza)');
      break;
      
    case 'Desconocido':
    default:
      showScanFeedback(`❌ ${result.ErrorMessage || 'Código no encontrado'}`, 'error');
      playSound('error');
      updateScanIndicator('error', 'Código no encontrado');
      break;
  }
  
  // Volver a estado ready tras 2 segundos
  setTimeout(() => {
    if (!elements.scanInput.disabled) {
      updateScanIndicator('ready', 'Listo para escanear');
    }
  }, 2000);
}

/**
 * Agrega un item al carrito o incrementa cantidad si ya existe
 * @param {Object} item - Item a agregar
 */
function agregarAlCarrito(item) {
  // Verificar stock (excepto si es balanza con importe forzado o permiteSinStock)
  // NOTA: El backend valida stock al confirmar, aquí solo avisamos visualmente
  const stockDisponible = item.stock ?? 0;
  const cantidadActual = ventaState.carrito
    .filter(i => i.productoId === item.productoId && i.varianteId === item.varianteId)
    .reduce((sum, i) => sum + i.cantidad, 0);
  
  // Buscar si ya existe en carrito (mismo producto + misma variante)
  const existingIndex = ventaState.carrito.findIndex(i => 
    i.productoId === item.productoId && i.varianteId === item.varianteId
  );
  
  if (existingIndex >= 0) {
    // Incrementar cantidad
    const nuevaCantidad = ventaState.carrito[existingIndex].cantidad + item.cantidad;
    
    // Advertencia visual si supera stock (no bloquear, backend valida)
    if (stockDisponible > 0 && nuevaCantidad > stockDisponible && !item.esBalanza) {
      showScanFeedback(`⚠️ Stock disponible: ${stockDisponible}. Se agregó igual (backend valida).`, 'warning');
    }
    
    ventaState.carrito[existingIndex].cantidad = nuevaCantidad;
    // Recalcular subtotal del item
    if (item.importeForzado && item.esBalanza) {
      // Para balanza, el importe viene calculado por kg
      ventaState.carrito[existingIndex].importeForzado = item.precio * nuevaCantidad;
    }
  } else {
    // Nuevo item
    ventaState.carrito.push({ ...item });
  }
  
  renderCarrito();
  updateTotal();
  updateConfirmButton();
}

/**
 * Renderiza la lista del carrito
 */
function renderCarrito() {
  if (ventaState.carrito.length === 0) {
    elements.carritoLista.innerHTML = '';
    elements.carritoEmpty.hidden = false;
    elements.carritoTotales.hidden = true;
    elements.btnLimpiarCarrito.disabled = true;
    elements.carritoCount.textContent = '0';
    return;
  }
  
  elements.carritoEmpty.hidden = true;
  elements.carritoTotales.hidden = false;
  elements.btnLimpiarCarrito.disabled = false;
  
  elements.carritoLista.innerHTML = ventaState.carrito.map((item, index) => `
    <article class="carrito-item" data-index="${index}" role="listitem">
      <div class="carrito-item-info">
        <strong class="carrito-item-nombre">${escapeHtml(item.productoNombre)}</strong>
        <div class="carrito-item-detalles">
          ${item.talle ? `<span class="badge badge-talle">${escapeHtml(item.talle)}</span>` : ''}
          ${item.color ? `<span class="badge badge-color">${escapeHtml(item.color)}</span>` : ''}
          ${item.esBalanza ? `<span class="badge badge-balanza">⚖️ Balanza</span>` : ''}
          <span class="carrito-item-precio">$${formatCurrency(item.precio)} c/u</span>
          ${item.stock !== null && item.stock !== undefined ? `<span class="carrito-item-stock ${item.stock < item.cantidad ? 'stock-bajo' : ''}">Stock: ${item.stock}</span>` : ''}
        </div>
      </div>
      
      <div class="carrito-item-controles">
        <div class="cantidad-control" role="group" aria-label="Cantidad de ${escapeHtml(item.productoNombre)}">
          <button type="button" class="btn btn-sm btn-ghost cantidad-btn" data-action="decrement" aria-label="Disminuir cantidad" ${item.cantidad <= 1 ? 'disabled' : ''}>−</button>
          <input 
            type="number" 
            class="cantidad-input" 
            value="${item.cantidad}" 
            min="1" 
            step="${item.esBalanza ? '0.001' : '1'}"
            data-index="${index}"
            aria-label="Cantidad"
            style="width: 70px; text-align: center;"
          >
          <button type="button" class="btn btn-sm btn-ghost cantidad-btn" data-action="increment" aria-label="Aumentar cantidad">+</button>
        </div>
        
        <span class="carrito-item-subtotal" aria-label="Subtotal">$${formatCurrency(calcularSubtotalItem(item))}</span>
        
        <button type="button" class="btn btn-ghost btn-sm btn-quitar" data-action="remove" data-index="${index}" aria-label="Quitar ${escapeHtml(item.productoNombre)}">
          <span aria-hidden="true">🗑️</span>
        </button>
      </div>
    </article>
  `).join('');
  
  elements.carritoCount.textContent = ventaState.carrito.length;
}

/**
 * Calcula subtotal de un item
 * @param {Object} item 
 * @returns {number}
 */
function calcularSubtotalItem(item) {
  if (item.importeForzado !== undefined && item.esBalanza) {
    return item.importeForzado;
  }
  return item.precio * item.cantidad;
}

/**
 * Actualiza totales y opciones de pago
 */
function updateTotal() {
  const subtotal = ventaState.carrito.reduce((sum, item) => sum + calcularSubtotalItem(item), 0);
  const total = subtotal; // Por ahora sin descuentos globales
  
  elements.subtotalValor.textContent = formatCurrency(subtotal);
  elements.descuentoValor.textContent = formatCurrency(0);
  elements.totalValor.textContent = formatCurrency(total);
  
  // Renderizar opciones de pago si no están
  if (elements.pagoOpciones.children.length === 0) {
    renderPagoOpciones();
  }
}

/**
 * Renderiza opciones de medio de pago
 * TODO: Obtener del backend /api/v1/medios-pago o configuración
 */
function renderPagoOpciones() {
  const medios = [
    { value: 'Efectivo', label: '💵 Efectivo', icon: '💵' },
    { value: 'MercadoPago', label: '📱 Mercado Pago', icon: '📱' },
    { value: 'TarjetaDebito', label: '💳 Tarjeta Débito', icon: '💳' },
    { value: 'TarjetaCredito', label: '💳 Tarjeta Crédito', icon: '💳' },
    { value: 'Transferencia', label: '🏦 Transferencia', icon: '🏦' },
    { value: 'CuentaCorriente', label: '📋 Cuenta Corriente', icon: '📋' }
  ];
  
  elements.pagoOpciones.innerHTML = medios.map((medio, i) => `
    <label class="pago-opcion">
      <input 
        type="radio" 
        name="modoPago" 
        value="${medio.value}" 
        ${medio.value === ventaState.modoPago ? 'checked' : ''}
        aria-label="${medio.label}"
      >
      <span class="pago-opcion-content">
        <span class="pago-opcion-icon" aria-hidden="true">${medio.icon}</span>
        <span class="pago-opcion-text">${medio.label}</span>
      </span>
    </label>
  `).join('');
}

/**
 * Actualiza estado del botón confirmar
 */
function updateConfirmButton() {
  elements.btnConfirmarVenta.disabled = ventaState.carrito.length === 0 || ventaState.procesando;
}

/**
 * Maneja clicks en el carrito (botones +/-, quitar)
 * @param {MouseEvent} e 
 */
function handleCarritoClick(e) {
  const btn = e.target.closest('[data-action]');
  if (!btn) return;
  
  const index = parseInt(btn.dataset.index, 10);
  const action = btn.dataset.action;
  
  if (isNaN(index) || index < 0 || index >= ventaState.carrito.length) return;
  
  switch (action) {
    case 'increment':
      incrementarCantidad(index);
      break;
    case 'decrement':
      decrementarCantidad(index);
      break;
    case 'remove':
      quitarDelCarrito(index);
      break;
  }
}

/**
 * Maneja cambios en input de cantidad
 * @param {Event} e 
 */
function handleCarritoChange(e) {
  const input = e.target.closest('.cantidad-input');
  if (!input) return;
  
  const index = parseInt(input.dataset.index, 10);
  if (isNaN(index) || index < 0 || index >= ventaState.carrito.length) return;
  
  const nuevaCantidad = parseFloat(input.value);
  if (isNaN(nuevaCantidad) || nuevaCantidad < 1) {
    input.value = ventaState.carrito[index].cantidad;
    return;
  }
  
  ventaState.carrito[index].cantidad = nuevaCantidad;
  renderCarrito();
  updateTotal();
}

/**
 * Incrementa cantidad de un item
 * @param {number} index 
 */
function incrementarCantidad(index) {
  const item = ventaState.carrito[index];
  const step = item.esBalanza ? 0.001 : 1;
  item.cantidad = Math.round((item.cantidad + step) * 1000) / 1000;
  renderCarrito();
  updateTotal();
}

/**
 * Decrementa cantidad de un item
 * @param {number} index 
 */
function decrementarCantidad(index) {
  const item = ventaState.carrito[index];
  const step = item.esBalanza ? 0.001 : 1;
  const nuevaCantidad = Math.round((item.cantidad - step) * 1000) / 1000;
  
  if (nuevaCantidad < 1) {
    quitarDelCarrito(index);
  } else {
    item.cantidad = nuevaCantidad;
    renderCarrito();
    updateTotal();
  }
}

/**
 * Quita un item del carrito
 * @param {number} index 
 */
function quitarDelCarrito(index) {
  ventaState.carrito.splice(index, 1);
  renderCarrito();
  updateTotal();
  updateConfirmButton();
  focusScanInput();
}

/**
 * Maneja cambio de medio de pago
 * @param {Event} e 
 */
function handlePagoChange(e) {
  if (e.target.type === 'radio' && e.target.name === 'modoPago') {
    ventaState.modoPago = e.target.value;
  }
}

/**
 * Maneja atajos de teclado globales
 * @param {KeyboardEvent} e 
 */
function handleGlobalKeydown(e) {
  // No interferir si estamos en un input
  if (e.target.tagName === 'INPUT' || e.target.tagName === 'TEXTAREA' || e.target.isContentEditable) {
    return;
  }
  
  switch (e.key) {
    case 'F1':
      e.preventDefault();
      showToast('Atajos: F2=Pago, F3=Buscar, Esc=Limpiar, Enter=Cobrar, Supr=Quitar');
      break;
    case 'F2':
      e.preventDefault();
      // Focar primera opción de pago
      const firstPago = elements.pagoOpciones.querySelector('input[type="radio"]');
      if (firstPago) firstPago.focus();
      break;
    case 'F3':
      e.preventDefault();
      // TODO: Abrir modal búsqueda de productos
      showToast('Búsqueda de productos: próximamente');
      break;
    case 'Enter':
      if (ventaState.carrito.length > 0 && !ventaState.procesando) {
        e.preventDefault();
        confirmarVenta();
      }
      break;
    case 'Delete':
      // Quitar último item (o seleccionado)
      if (ventaState.carrito.length > 0) {
        e.preventDefault();
        quitarDelCarrito(ventaState.carrito.length - 1);
      }
      break;
    case 'Escape':
      elements.scanInput.value = '';
      scanBuffer.chars = [];
      updateScanIndicator('ready', 'Listo para escanear');
      focusScanInput();
      break;
  }
}

/**
 * Mantiene el foco en el campo de escaneo al clickear en áreas vacías
 * @param {MouseEvent} e 
 */
function maintainScanFocus(e) {
  // Si el click no fue en un elemento interactivo del carrito, re-enfocar
  const interactive = e.target.closest('button, input, select, a, [role="button"]');
  const inCarrito = e.target.closest('.carrito-item');
  
  if (!interactive && !inCarrito) {
    focusScanInput();
  }
}

/**
 * Pone foco en el campo de escaneo
 */
function focusScanInput() {
  if (elements.scanInput && !elements.scanInput.disabled) {
    elements.scanInput.focus();
    elements.scanInput.select();
  }
}

/**
 * Actualiza indicador visual de estado de escaneo
 * @param {string} state - 'ready' | 'scanning' | 'success' | 'error' | 'stock'
 * @param {string} text 
 */
function updateScanIndicator(state, text) {
  const dot = elements.scanIndicator.querySelector('.scan-dot');
  const textEl = elements.scanIndicator;
  
  // Remover clases previas
  elements.scanIndicator.classList.remove('scan-indicator--ready', 'scan-indicator--scanning', 'scan-indicator--success', 'scan-indicator--error', 'scan-indicator--stock');
  
  // Agregar clase nueva
  elements.scanIndicator.classList.add(`scan-indicator--${state}`);
  textEl.childNodes[1].textContent = ` ${text}`;
}

/**
 * Muestra feedback de escaneo (toast temporal)
 * @param {string} message 
 * @param {string} type - 'success' | 'error' | 'warning'
 */
function showScanFeedback(message, type) {
  elements.scanFeedback.hidden = false;
  elements.scanFeedback.textContent = message;
  elements.scanFeedback.className = `scan-feedback scan-feedback--${type}`;
  
  // Auto-ocultar
  setTimeout(() => {
    elements.scanFeedback.hidden = true;
  }, 3000);
}

/**
 * Reproduce sonido de feedback
 * @param {string} type - 'success' | 'error' | 'warning'
 */
function playSound(type) {
  // Usar Web Audio API para sonidos simples sin archivos externos
  try {
    const ctx = new (window.AudioContext || window.webkitAudioContext)();
    const oscillator = ctx.createOscillator();
    const gainNode = ctx.createGain();
    
    oscillator.connect(gainNode);
    gainNode.connect(ctx.destination);
    
    switch (type) {
      case 'success':
        oscillator.frequency.value = 880; // La5
        oscillator.type = 'sine';
        gainNode.gain.setValueAtTime(0.1, ctx.currentTime);
        gainNode.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 0.2);
        oscillator.start();
        oscillator.stop(ctx.currentTime + 0.2);
        break;
      case 'error':
        oscillator.frequency.value = 220; // La3
        oscillator.type = 'square';
        gainNode.gain.setValueAtTime(0.1, ctx.currentTime);
        gainNode.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 0.3);
        oscillator.start();
        oscillator.stop(ctx.currentTime + 0.3);
        break;
      case 'warning':
        oscillator.frequency.value = 440; // La4
        oscillator.type = 'triangle';
        gainNode.gain.setValueAtTime(0.08, ctx.currentTime);
        gainNode.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 0.25);
        oscillator.start();
        oscillator.stop(ctx.currentTime + 0.25);
        break;
    }
  } catch (err) {
    // Silenciar errores de audio (permiso, contexto suspendido, etc.)
    console.debug('[Venta] Audio no disponible:', err.message);
  }
}

/**
 * Confirma la venta llamando al backend
 */
async function confirmarVenta() {
  if (ventaState.carrito.length === 0 || ventaState.procesando) return;
  
  ventaState.procesando = true;
  elements.btnConfirmarVenta.disabled = true;
  elements.btnConfirmarVenta.innerHTML = '<span class="spinner" aria-hidden="true"></span> Procesando...';
  
  try {
    // Preparar request según VentaCrearRequest del backend
    const detalles = ventaState.carrito.map(item => ({
      ProductoId: item.productoId,
      VarianteId: item.varianteId || undefined,
      Cantidad: item.cantidad,
      PrecioUnitario: item.precio,
      Descuento: 0
    }));
    
    const pagos = [{
      Medio: ventaState.modoPago,
      Monto: ventaState.carrito.reduce((sum, item) => sum + calcularSubtotalItem(item), 0),
      ReferenciaExterna: null,
      Metadatos: {}
    }];
    
    const request = {
      Detalles: detalles,
      Pagos: pagos,
      ClienteId: null,
      Observaciones: `Venta desde Caja - ${new Date().toLocaleString('es-AR')}`,
      Descuento: 0
    };
    
    const venta = await api.post('/ventas', request);
    
    // Éxito
    showToast(`✅ Venta #${venta.Id} confirmada — Total: $${formatCurrency(venta.Total)}`, 'success');
    playSound('success');
    
    // Limpiar carrito
    nuevaVenta();
    
  } catch (err) {
    // Manejar errores específicos
    let mensaje = err.message || 'Error al confirmar venta';
    
    if (err.status === 409) {
      // Conflicto: stock insuficiente o sin arqueo abierto
      if (mensaje.includes('Stock insuficiente') || mensaje.includes('stock')) {
        mensaje = `❌ ${mensaje}`;
        playSound('error');
      } else if (mensaje.includes('arqueo')) {
        mensaje = `❌ ${mensaje}`;
        playSound('error');
      }
    } else if (err.status === 400) {
      mensaje = `❌ Datos inválidos: ${mensaje}`;
      playSound('error');
    } else {
      playSound('error');
    }
    
    showToast(mensaje, 'error');
  } finally {
    ventaState.procesando = false;
    elements.btnConfirmarVenta.disabled = ventaState.carrito.length === 0;
    elements.btnConfirmarVenta.innerHTML = '<span aria-hidden="true">💰</span> Cobrar';
    focusScanInput();
  }
}

/**
 * Limpia el carrito para una nueva venta
 */
function limpiarCarrito() {
  if (ventaState.carrito.length === 0) return;
  
  if (confirm('¿Vaciar el carrito? Se perderán todos los items.')) {
    ventaState.carrito = [];
    renderCarrito();
    updateTotal();
    updateConfirmButton();
    showToast('Carrito vaciado', 'success');
    focusScanInput();
  }
}

/**
 * Inicia una venta completamente nueva (limpia todo)
 */
function nuevaVenta() {
  ventaState.carrito = [];
  ventaState.modoPago = 'Efectivo';
  renderCarrito();
  updateTotal();
  updateConfirmButton();
  renderPagoOpciones();
  focusScanInput();
}

/**
 * Formatea moneda en español argentino
 * @param {number} amount 
 * @returns {string}
 */
function formatCurrency(amount) {
  return new Intl.NumberFormat('es-AR', {
    style: 'currency',
    currency: 'ARS',
    minimumFractionDigits: 2,
    maximumFractionDigits: 2
  }).format(amount);
}

/**
 * Formatea peso en kg
 * @param {number} kg 
 * @returns {string}
 */
function formatWeight(kg) {
  if (kg >= 1) {
    return `${kg.toFixed(3)} kg`;
  }
  return `${(kg * 1000).toFixed(0)} g`;
}

/**
 * Toast global (reutiliza el de main.js si existe, sino crea uno)
 * @param {string} message 
 * @param {string} type 
 */
function showToast(message, type = 'info') {
  // Buscar función global o crear propia
  if (window.showToast) {
    window.showToast(message);
    return;
  }
  
  const existing = document.querySelector('.toast');
  if (existing) existing.remove();
  
  const toast = document.createElement('div');
  toast.className = `toast toast--${type}`;
  toast.setAttribute('role', 'status');
  toast.setAttribute('aria-live', 'polite');
  toast.textContent = message;
  
  document.body.appendChild(toast);
  
  requestAnimationFrame(() => toast.classList.add('show'));
  
  setTimeout(() => {
    toast.classList.remove('show');
    setTimeout(() => toast.remove(), 200);
  }, 3000);
}

export default { initVenta };