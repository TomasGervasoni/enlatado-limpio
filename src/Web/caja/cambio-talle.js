/**
 * cambio-talle.js — Pantalla de Cambio de Talle
 * 
 * FLUJO:
 * 1. Paso 1: Escanear la prenda que DEVUELVEN (código original)
 * 2. Paso 2: Escanear la prenda que SE LLEVAN (código nuevo)
 * 3. Llamar endpoint atómico de cambio (POST /api/v1/cambios/talle)
 * 4. Mostrar diferencia a cobrar o a favor
 * 
 * El backend maneja:
 * - Devolver stock de la prenda original
 * - Descontar stock de la prenda nueva
 * - Calcular diferencia de precio
 * - Registrar movimiento de tipo "Cambio" en MovimientoStock
 * 
 * REFERENCIAS:
 * - Fetch API: https://developer.mozilla.org/en-US/docs/Web/API/Fetch_API
 * - Barcode scanner HID: https://www.gs1.org/standards/barcodes
 */

import { api } from '../shared/api.js';
import { escapeHtml, formatCurrency } from './main.js';

/**
 * Estado de la pantalla de cambio de talle
 * @typedef {Object} CambioTalleState
 * @property {number} paso - 1 = prenda devuelta, 2 = prenda nueva, 3 = resultado
 * @property {Object|null} prendaDevuelta - Datos de la prenda escaneada en paso 1
 * @property {Object|null} prendaNueva - Datos de la prenda escaneada en paso 2
 * @property {Object|null} resultado - Respuesta del endpoint de cambio
 * @property {boolean} procesando - Si hay request en curso
 */
let cambioState = {
  paso: 1,
  prendaDevuelta: null,
  prendaNueva: null,
  resultado: null,
  procesando: false
};

/**
 * Buffer para detector de escaneo (igual que venta.js)
 * @type {Object}
 */
const scanBuffer = {
  chars: [],
  lastKeyTime: 0,
  timeoutId: null
};

const SCAN_CONFIG = {
  keyIntervalThreshold: 50,
  minCodeLength: 8,
  maxCodeLength: 20
};

/**
 * Elementos DOM cacheados
 * @type {Object}
 */
const elements = {};

/**
 * Inicializa la pantalla de cambio de talle
 * @param {HTMLElement} container - Contenedor donde montar
 * @param {Object} user - Usuario autenticado
 */
export function initCambioTalle(container, user) {
  container.innerHTML = getCambioTalleHTML(user);
  cacheElements(container);
  setupEventListeners();
  focusScanInput();
  renderPasoActual();
}

/**
 * Genera HTML de la pantalla
 * @param {Object} user 
 * @returns {string}
 */
function getCambioTalleHTML(user) {
  return `
    <section class="cambio-talle-screen" aria-label="Cambio de talle">
      <header class="cambio-talle-header">
        <h1>Cambio de Talle</h1>
        <div class="cambio-talle-user">${escapeHtml(user?.nombreCompleto || user?.email || 'Usuario')}</div>
      </header>
      
      <div class="cambio-talle-layout">
        <!-- Panel 1: Prenda que devuelven -->
        <article class="paso-panel" id="panelDevuelta" aria-labelledby="paso1Titulo">
          <header class="paso-header">
            <div class="paso-numero" id="paso1Numero">1</div>
            <div class="paso-titulo" id="paso1Titulo">
              <h2>Prenda que devuelven</h2>
              <p>Escaneá el código de la prenda original</p>
            </div>
          </header>
          <div class="paso-content" id="contentDevuelta">
            <div class="paso-empty" id="emptyDevuelta">
              <div class="paso-empty-icon" aria-hidden="true">🔄</div>
              <p>Esperando escaneo...</p>
              <p class="scan-hint">El lector funciona como teclado: solo escaneá</p>
            </div>
            <div class="paso-result" id="resultDevuelta" hidden>
              <!-- Se llena dinámicamente -->
            </div>
          </div>
          <div class="paso-actions" id="actionsDevuelta" hidden>
            <button type="button" class="btn btn-secondary" id="btnCambiarDevuelta" aria-label="Cambiar prenda devuelta">
              Cambiar prenda
            </button>
          </div>
        </article>
        
        <!-- Panel 2: Prenda que se llevan -->
        <article class="paso-panel" id="panelNueva" aria-labelledby="paso2Titulo">
          <header class="paso-header">
            <div class="paso-numero pendiente" id="paso2Numero">2</div>
            <div class="paso-titulo" id="paso2Titulo">
              <h2>Prenda que se llevan</h2>
              <p>Escaneá el código de la prenda nueva</p>
            </div>
          </header>
          <div class="paso-content" id="contentNueva">
            <div class="paso-empty" id="emptyNueva">
              <div class="paso-empty-icon" aria-hidden="true">🏷️</div>
              <p>Primero escaneá la prenda devuelta</p>
            </div>
            <div class="paso-result" id="resultNueva" hidden>
              <!-- Se llena dinámicamente -->
            </div>
          </div>
          <div class="paso-actions" id="actionsNueva" hidden>
            <button type="button" class="btn btn-secondary" id="btnCambiarNueva" aria-label="Cambiar prenda nueva">
              Cambiar prenda
            </button>
            <button type="button" class="btn btn-primary" id="btnProcesarCambio" aria-label="Procesar cambio de talle">
              Procesar cambio
            </button>
          </div>
        </article>
      </div>
      
      <!-- Panel de resultado (se muestra al final) -->
      <div class="resultado-panel" id="panelResultado" hidden aria-label="Resultado del cambio">
        <div class="diferencia-panel" id="diferenciaPanel">
          <span class="diferencia-label" id="diferenciaLabel">Calculando...</span>
          <div class="diferencia-monto" id="diferenciaMonto">$0,00</div>
          <p class="diferencia-detalle" id="diferenciaDetalle"></p>
        </div>
        <div class="resultado-detalles" id="resultadoDetalles"></div>
        <div class="paso-actions">
          <button type="button" class="btn btn-primary btn-lg" id="btnNuevoCambio" aria-label="Iniciar nuevo cambio">
            <span aria-hidden="true">🔄</span> Nuevo cambio
          </button>
        </div>
      </div>
    </section>
  `;
}

/**
 * Cachea elementos DOM
 * @param {HTMLElement} container 
 */
function cacheElements(container) {
  // Paneles
  elements.panelDevuelta = container.querySelector('#panelDevuelta');
  elements.panelNueva = container.querySelector('#panelNueva');
  elements.panelResultado = container.querySelector('#panelResultado');
  
  // Paso 1
  elements.paso1Numero = container.querySelector('#paso1Numero');
  elements.emptyDevuelta = container.querySelector('#emptyDevuelta');
  elements.resultDevuelta = container.querySelector('#resultDevuelta');
  elements.actionsDevuelta = container.querySelector('#actionsDevuelta');
  elements.btnCambiarDevuelta = container.querySelector('#btnCambiarDevuelta');
  
  // Paso 2
  elements.paso2Numero = container.querySelector('#paso2Numero');
  elements.emptyNueva = container.querySelector('#emptyNueva');
  elements.resultNueva = container.querySelector('#resultNueva');
  elements.actionsNueva = container.querySelector('#actionsNueva');
  elements.btnCambiarNueva = container.querySelector('#btnCambiarNueva');
  elements.btnProcesarCambio = container.querySelector('#btnProcesarCambio');
  
  // Resultado
  elements.diferenciaPanel = container.querySelector('#diferenciaPanel');
  elements.diferenciaLabel = container.querySelector('#diferenciaLabel');
  elements.diferenciaMonto = container.querySelector('#diferenciaMonto');
  elements.diferenciaDetalle = container.querySelector('#diferenciaDetalle');
  elements.resultadoDetalles = container.querySelector('#resultadoDetalles');
  elements.btnNuevoCambio = container.querySelector('#btnNuevoCambio');
  
  // Input de escaneo (creado dinámicamente en cada paso)
  elements.scanInput = null;
}

/**
 * Configura event listeners
 */
function setupEventListeners() {
  // Botones de navegación
  elements.btnCambiarDevuelta.addEventListener('click', () => reiniciarPaso(1));
  elements.btnCambiarNueva.addEventListener('click', () => reiniciarPaso(2));
  elements.btnProcesarCambio.addEventListener('click', procesarCambio);
  elements.btnNuevoCambio.addEventListener('click', reiniciarTodo);
  
  // Atajos globales
  document.addEventListener('keydown', handleGlobalKeydown);
}

/**
 * Renderiza el paso actual
 */
function renderPasoActual() {
  // Ocultar todos los paneles de resultado
  [elements.panelResultado, elements.resultDevuelta, elements.resultNueva].forEach(el => {
    if (el) el.hidden = true;
  });
  
  // Mostrar empty states y actions según paso
  switch (cambioState.paso) {
    case 1:
      elements.emptyDevuelta.hidden = false;
      elements.actionsDevuelta.hidden = true;
      elements.emptyNueva.hidden = false;
      elements.actionsNueva.hidden = true;
      elements.paso1Numero.classList.remove('pendiente', 'completado');
      elements.paso2Numero.classList.add('pendiente');
      elements.paso2Numero.classList.remove('completado');
      break;
    case 2:
      elements.emptyDevuelta.hidden = true;
      elements.resultDevuelta.hidden = false;
      elements.actionsDevuelta.hidden = false;
      elements.emptyNueva.hidden = false;
      elements.actionsNueva.hidden = true;
      elements.paso1Numero.classList.add('completado');
      elements.paso1Numero.classList.remove('pendiente');
      elements.paso2Numero.classList.remove('pendiente');
      elements.paso2Numero.classList.remove('completado');
      break;
    case 3:
      // Mostrar resultado final
      elements.panelDevuelta.hidden = true;
      elements.panelNueva.hidden = true;
      elements.panelResultado.hidden = false;
      break;
  }
  
  // Crear input de escaneo para el paso actual
  createScanInput();
}

/**
 * Crea el input de escaneo invisible para detectar teclas
 */
function createScanInput() {
  // Remover input anterior si existe
  if (elements.scanInput) {
    elements.scanInput.remove();
  }
  
  // Crear input oculto pero accesible para el teclado
  const input = document.createElement('input');
  input.type = 'text';
  input.id = 'cambioScanInput';
  input.className = 'visually-hidden';
  input.setAttribute('aria-label', cambioState.paso === 1 ? 'Escaneo prenda devuelta' : 'Escaneo prenda nueva');
  input.autocomplete = 'off';
  input.autocorrect = 'off';
  input.autocapitalize = 'off';
  input.spellcheck = false;
  input.addEventListener('keydown', handleScanKeydown);
  
  document.body.appendChild(input);
  elements.scanInput = input;
  
  // Enfocar
  setTimeout(() => input.focus(), 0);
}

/**
 * Maneja keydown en input de escaneo
 * @param {KeyboardEvent} e 
 */
function handleScanKeydown(e) {
  const now = performance.now();
  const key = e.key;
  
  if (key === 'Enter') {
    e.preventDefault();
    const codigo = scanBuffer.chars.join('').trim();
    scanBuffer.chars = [];
    
    if (codigo.length >= SCAN_CONFIG.minCodeLength && codigo.length <= SCAN_CONFIG.maxCodeLength) {
      procesarEscaneoPaso(codigo);
    } else if (codigo.length > 0) {
      showToast('Código muy corto o largo', 'error');
      playSound('error');
    }
    return;
  }
  
  if (key === 'Escape') {
    scanBuffer.chars = [];
    return;
  }
  
  if (key.length === 1 && !e.ctrlKey && !e.metaKey && !e.altKey) {
    const timeSinceLastKey = now - scanBuffer.lastKeyTime;
    
    if (scanBuffer.chars.length === 0 || timeSinceLastKey > SCAN_CONFIG.keyIntervalThreshold * 3) {
      scanBuffer.chars = [key];
    } else {
      scanBuffer.chars.push(key);
    }
    
    scanBuffer.lastKeyTime = now;
    
    clearTimeout(scanBuffer.timeoutId);
    scanBuffer.timeoutId = setTimeout(() => {
      scanBuffer.chars = [];
    }, 500);
  }
}

/**
 * Procesa escaneo según el paso actual
 * @param {string} codigo 
 */
async function procesarEscaneoPaso(codigo) {
  const isPaso1 = cambioState.paso === 1;
  const targetEmpty = isPaso1 ? elements.emptyDevuelta : elements.emptyNueva;
  const targetResult = isPaso1 ? elements.resultDevuelta : elements.resultNueva;
  const targetActions = isPaso1 ? elements.actionsDevuelta : elements.actionsNueva;
  const targetNumero = isPaso1 ? elements.paso1Numero : elements.paso2Numero;
  
  // Mostrar estado de carga
  targetEmpty.hidden = true;
  targetResult.hidden = false;
  targetResult.innerHTML = '<div class="cargando"><span class="spinner" aria-hidden="true"></span> Consultando código...</div>';
  targetActions.hidden = true;
  
  elements.scanInput.disabled = true;
  
  try {
    const result = await api.get(`/scan/${encodeURIComponent(codigo)}`);
    
    if (result.Tipo === 'Desconocido') {
      throw new Error(result.ErrorMessage || 'Código no encontrado en esta sucursal');
    }
    
    // Solo aceptar Variante (con talle/color) para cambios
    if (result.Tipo !== 'Variante') {
      throw new Error('Solo se pueden cambiar prendas con talle/color (variantes). Productos simples o balanza no aplican.');
    }
    
    // Verificar stock de la prenda nueva (paso 2)
    if (!isPaso1 && result.StockActual !== null && result.StockActual < 1) {
      throw new Error(`Sin stock disponible para ${result.ProductoNombre} ${result.Talle || ''} ${result.Color || ''}`);
    }
    
    // Guardar datos
    const prendaData = {
      productoId: result.ProductoId,
      productoNombre: result.ProductoNombre,
      varianteId: result.VarianteId,
      varianteNombre: result.VarianteNombre,
      talle: result.Talle,
      color: result.Color,
      precio: result.PrecioFinal,
      stock: result.StockActual,
      codigoBarras: result.CodigoBarras
    };
    
    if (isPaso1) {
      cambioState.prendaDevuelta = prendaData;
      renderPrendaResult(elements.resultDevuelta, prendaData, 'devuelta');
      targetActions.hidden = false;
      
      // Avanzar a paso 2
      cambioState.paso = 2;
      setTimeout(() => {
        renderPasoActual();
        showToast('✅ Prenda devuelta registrada. Escaneá la prenda nueva.', 'success');
        playSound('success');
      }, 500);
    } else {
      cambioState.prendaNueva = prendaData;
      renderPrendaResult(elements.resultNueva, prendaData, 'nueva');
      targetActions.hidden = false;
      
      // Habilitar botón procesar
      elements.btnProcesarCambio.disabled = false;
      
      showToast('✅ Prenda nueva registrada. Podés procesar el cambio.', 'success');
      playSound('success');
    }
    
  } catch (err) {
    targetResult.innerHTML = `
      <div class="scan-feedback scan-feedback--error" role="alert">
        ❌ ${escapeHtml(err.message)}
      </div>
    `;
    targetActions.hidden = false;
    playSound('error');
  } finally {
    elements.scanInput.disabled = false;
    elements.scanInput.focus();
  }
}

/**
 * Renderiza resultado de prenda escaneada
 * @param {HTMLElement} container 
 * @param {Object} prenda 
 * @param {string} tipo - 'devuelta' | 'nueva'
 */
function renderPrendaResult(container, prenda, tipo) {
  const badgeClass = tipo === 'devuelta' ? 'badge-devolucion' : 'badge-nueva';
  const badgeText = tipo === 'devuelta' ? '🔄 Devuelven' : '🏷️ Se llevan';
  
  container.innerHTML = `
    <div class="result-item">
      <div class="result-header">
        <h3>${escapeHtml(prenda.productoNombre)}</h3>
        <span class="badge ${badgeClass}">${badgeText}</span>
      </div>
      <div class="detalles">
        ${prenda.talle ? `<span class="badge badge-talle">${escapeHtml(prenda.talle)}</span>` : ''}
        ${prenda.color ? `<span class="badge badge-color">${escapeHtml(prenda.color)}</span>` : ''}
        <span class="precio">$${formatCurrency(prenda.precio)}</span>
        ${prenda.stock !== null ? `<span class="stock ${prenda.stock < 1 ? 'stock-bajo' : ''}">Stock: ${prenda.stock}</span>` : ''}
      </div>
      <div class="codigo">Código: ${escapeHtml(prenda.codigoBarras)}</div>
    </div>
  `;
}

/**
 * Procesa el cambio llamando al endpoint atómico
 */
async function procesarCambio() {
  if (!cambioState.prendaDevuelta || !cambioState.prendaNueva) return;
  if (cambioState.procesando) return;
  
  cambioState.procesando = true;
  elements.btnProcesarCambio.disabled = true;
  elements.btnProcesarCambio.innerHTML = '<span class="spinner" aria-hidden="true"></span> Procesando...';
  
  try {
    const request = {
      VarianteDevueltaId: cambioState.prendaDevuelta.varianteId,
      VarianteNuevaId: cambioState.prendaNueva.varianteId,
      Observaciones: `Cambio de talle desde Caja - ${new Date().toLocaleString('es-AR')}`
    };
    
    const resultado = await api.post('/cambios/talle', request);
    cambioState.resultado = resultado;
    cambioState.paso = 3;
    
    renderResultado(resultado);
    renderPasoActual();
    
    // Sonido según resultado
    if (resultado.Diferencia > 0) {
      playSound('warning'); // A cobrar
    } else if (resultado.Diferencia < 0) {
      playSound('success'); // A favor
    } else {
      playSound('success'); // Neutro
    }
    
    showToast('✅ Cambio procesado correctamente', 'success');
    
  } catch (err) {
    let mensaje = err.message || 'Error al procesar cambio';
    
    if (err.status === 409) {
      if (mensaje.includes('Stock') || mensaje.includes('stock')) {
        mensaje = `❌ ${mensaje}`;
      } else if (mensaje.includes('arqueo')) {
        mensaje = `❌ ${mensaje}`;
      }
    } else if (err.status === 400) {
      mensaje = `❌ Datos inválidos: ${mensaje}`;
    }
    
    playSound('error');
    showToast(mensaje, 'error');
  } finally {
    cambioState.procesando = false;
    elements.btnProcesarCambio.disabled = false;
    elements.btnProcesarCambio.innerHTML = 'Procesar cambio';
  }
}

/**
 * Renderiza el resultado final del cambio
 * @param {Object} resultado 
 */
function renderResultado(resultado) {
  const diferencia = resultado.Diferencia || 0;
  const esCobrar = diferencia > 0;
  const esFavor = diferencia < 0;
  const esNeutro = diferencia === 0;
  
  // Panel de diferencia
  elements.diferenciaPanel.className = 'diferencia-panel';
  if (esCobrar) elements.diferenciaPanel.classList.add('diferencia-panel--cobrar');
  else if (esFavor) elements.diferenciaPanel.classList.add('diferencia-panel--favor');
  else elements.diferenciaPanel.classList.add('diferencia-panel--neutro');
  
  elements.diferenciaLabel.textContent = esCobrar ? 'A COBRAR' : (esFavor ? 'A FAVOR DEL CLIENTE' : 'SIN DIFERENCIA');
  elements.diferenciaMonto.textContent = formatCurrency(Math.abs(diferencia));
  
  let detalleText = '';
  if (esCobrar) {
    detalleText = `El cliente debe abonar la diferencia de precio. Medio de pago: ${resultado.MedioPago || 'Efectivo'}`;
  } else if (esFavor) {
    detalleText = `Queda saldo a favor del cliente por $${formatCurrency(Math.abs(diferencia))}. Se acredita en cuenta corriente.`;
  } else {
    detalleText = 'Mismo precio. Cambio directo sin diferencia.';
  }
  elements.diferenciaDetalle.textContent = detalleText;
  
  // Detalles completos
  elements.resultadoDetalles.innerHTML = `
    <div class="result-item">
      <h3>Prenda devuelta</h3>
      <div class="detalles">
        ${cambioState.prendaDevuelta.productoNombre} 
        ${cambioState.prendaDevuelta.talle ? `/ ${cambioState.prendaDevuelta.talle}` : ''}
        ${cambioState.prendaDevuelta.color ? `/ ${cambioState.prendaDevuelta.color}` : ''}
        <span class="precio">$${formatCurrency(cambioState.prendaDevuelta.precio)}</span>
      </div>
    </div>
    <div class="result-item">
      <h3>Prenda nueva</h3>
      <div class="detalles">
        ${cambioState.prendaNueva.productoNombre} 
        ${cambioState.prendaNueva.talle ? `/ ${cambioState.prendaNueva.talle}` : ''}
        ${cambioState.prendaNueva.color ? `/ ${cambioState.prendaNueva.color}` : ''}
        <span class="precio">$${formatCurrency(cambioState.prendaNueva.precio)}</span>
      </div>
    </div>
    <div class="result-item">
      <h3>Detalle del cambio</h3>
      <div class="detalles">
        <p>ID Cambio: #${resultado.Id}</p>
        <p>Fecha: ${new Date(resultado.Fecha).toLocaleString('es-AR')}</p>
        ${resultado.MovimientoStockId ? `<p>Movimiento Stock: #${resultado.MovimientoStockId}</p>` : ''}
      </div>
    </div>
  `;
}

/**
 * Reinicia un paso específico
 * @param {number} paso 
 */
function reiniciarPaso(paso) {
  if (paso === 1) {
    cambioState.prendaDevuelta = null;
    cambioState.paso = 1;
  } else if (paso === 2) {
    cambioState.prendaNueva = null;
    cambioState.paso = 2;
  }
  renderPasoActual();
  showToast('Escaneá nuevamente', 'info');
}

/**
 * Reinicia todo el flujo
 */
function reiniciarTodo() {
  cambioState = {
    paso: 1,
    prendaDevuelta: null,
    prendaNueva: null,
    resultado: null,
    procesando: false
  };
  
  elements.panelDevuelta.hidden = false;
  elements.panelNueva.hidden = false;
  elements.panelResultado.hidden = true;
  
  renderPasoActual();
  showToast('Nuevo cambio iniciado', 'info');
}

/**
 * Maneja atajos globales
 * @param {KeyboardEvent} e 
 */
function handleGlobalKeydown(e) {
  if (e.target.tagName === 'INPUT' || e.target.tagName === 'TEXTAREA' || e.target.isContentEditable) return;
  
  switch (e.key) {
    case 'Escape':
      if (cambioState.paso === 3) {
        reiniciarTodo();
      } else if (cambioState.paso === 2 && cambioState.prendaNueva) {
        reiniciarPaso(2);
      } else if (cambioState.paso === 1 && cambioState.prendaDevuelta) {
        reiniciarPaso(1);
      }
      break;
    case 'Enter':
      if (cambioState.paso === 2 && cambioState.prendaNueva && !cambioState.procesando) {
        e.preventDefault();
        procesarCambio();
      }
      break;
  }
}

/**
 * Enfoca el input de escaneo
 */
function focusScanInput() {
  if (elements.scanInput) {
    elements.scanInput.focus();
  }
}

/**
 * Toast global
 * @param {string} message 
 * @param {string} type 
 */
function showToast(message, type = 'info') {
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

/**
 * Sonido de feedback
 * @param {string} type 
 */
function playSound(type) {
  try {
    const ctx = new (window.AudioContext || window.webkitAudioContext)();
    const oscillator = ctx.createOscillator();
    const gainNode = ctx.createGain();
    
    oscillator.connect(gainNode);
    gainNode.connect(ctx.destination);
    
    switch (type) {
      case 'success':
        oscillator.frequency.value = 880; oscillator.type = 'sine';
        gainNode.gain.setValueAtTime(0.1, ctx.currentTime);
        gainNode.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 0.2);
        oscillator.start(); oscillator.stop(ctx.currentTime + 0.2);
        break;
      case 'error':
        oscillator.frequency.value = 220; oscillator.type = 'square';
        gainNode.gain.setValueAtTime(0.1, ctx.currentTime);
        gainNode.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 0.3);
        oscillator.start(); oscillator.stop(ctx.currentTime + 0.3);
        break;
      case 'warning':
        oscillator.frequency.value = 440; oscillator.type = 'triangle';
        gainNode.gain.setValueAtTime(0.08, ctx.currentTime);
        gainNode.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 0.25);
        oscillator.start(); oscillator.stop(ctx.currentTime + 0.25);
        break;
    }
  } catch (err) {
    console.debug('[CambioTalle] Audio no disponible:', err.message);
  }
}

export default { initCambioTalle };