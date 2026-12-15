/**
 * escanear.js — Pantalla de escaneo con cámara
 * Usa BarcodeDetector nativo cuando está disponible, fallback a @zxing/browser
 * Pide permiso de cámara con explicación; corta la cámara al salir de la pantalla
 */

import { api } from '../../shared/api.js';
import { navigate, showToast } from '../router.js';

let videoElement = null;
let stream = null;
let barcodeDetector = null;
let zxingReader = null;
let isScanning = false;
let lastScannedCode = null;
let scanCooldown = false;

/**
 * Crea la pantalla de escaneo
 * @param {Object|null} user - Usuario autenticado
 * @returns {HTMLElement}
 */
export async function renderEscanear(user) {
  const section = document.createElement('section');
  section.className = 'screen-escanear';
  section.setAttribute('aria-label', 'Escanear código de barras');

  section.innerHTML = `
    <header class="screen-header">
      <h1>Escanear código</h1>
      <p class="screen-subtitle">Apunta la cámara a un código de barras</p>
    </header>

    <div class="scanner-container" role="region" aria-label="Vista de cámara">
      <div class="camera-wrapper">
        <video id="scannerVideo" class="scanner-video" playsinline aria-hidden="true"></video>
        <div class="scanner-overlay" aria-hidden="true">
          <div class="scan-frame">
            <div class="scan-corner tl"></div>
            <div class="scan-corner tr"></div>
            <div class="scan-corner bl"></div>
            <div class="scan-corner br"></div>
            <div class="scan-line" aria-hidden="true"></div>
          </div>
        </div>
        <div id="cameraPlaceholder" class="camera-placeholder hidden" aria-live="polite">
          <span class="placeholder-icon" aria-hidden="true">📷</span>
          <p>Permite el acceso a la cámara para escanear</p>
          <button class="btn btn-primary" id="requestCameraBtn">Permitir cámara</button>
        </div>
        <div id="cameraError" class="camera-error hidden" aria-live="assertive">
          <span class="error-icon" aria-hidden="true">⚠️</span>
          <p id="cameraErrorMsg">Error al acceder a la cámara</p>
          <button class="btn btn-secondary" id="retryCameraBtn">Reintentar</button>
        </div>
      </div>
    </div>

    <div class="scanner-controls">
      <button class="btn btn-primary btn-lg" id="toggleTorchBtn" disabled aria-label="Activar/desactivar linterna">
        <span class="btn-icon" aria-hidden="true">🔦</span>
        <span class="btn-text">Linterna</span>
      </button>
      <button class="btn btn-secondary btn-lg" id="manualEntryBtn" aria-label="Ingresar código manualmente">
        <span class="btn-icon" aria-hidden="true">⌨️</span>
        <span class="btn-text">Ingreso manual</span>
      </button>
    </div>

    <section class="scan-result hidden" id="scanResult" aria-live="polite" aria-label="Resultado del escaneo">
      <h2 class="result-title">Código detectado</h2>
      <div class="result-content">
        <code class="result-code" id="resultCode"></code>
        <div class="result-type" id="resultType"></div>
      </div>
      <div class="result-actions">
        <button class="btn btn-primary" id="buscarProductoBtn">Buscar producto</button>
        <button class="btn btn-secondary" id="escanearOtroBtn">Escanear otro</button>
      </div>
    </section>

    <section class="producto-resultado hidden" id="productoResultado" aria-live="polite" aria-label="Información del producto">
      <h2 class="result-title">Producto encontrado</h2>
      <div class="producto-card" id="productoCard"></div>
      <div class="result-actions">
        <button class="btn btn-primary" id="agregarIngresoBtn">Agregar a ingreso</button>
        <button class="btn btn-secondary" id="escanearOtroBtn2">Escanear otro</button>
      </div>
    </section>

    <!-- Modal ingreso manual -->
    <dialog id="manualEntryDialog" class="manual-dialog">
      <form method="dialog">
        <h2>Ingresar código manualmente</h2>
        <div class="form-field">
          <label for="manualCode">Código de barras</label>
          <input type="text" id="manualCode" name="manualCode" placeholder="Ej: 7791234567890" autocomplete="off" required pattern="[0-9]{8,14}" inputmode="numeric">
          <div class="form-error" id="manualCodeError"></div>
        </div>
        <div class="dialog-actions">
          <button class="btn btn-secondary" value="cancel">Cancelar</button>
          <button class="btn btn-primary" value="confirm" id="manualConfirmBtn">Buscar</button>
        </div>
      </form>
    </dialog>
  `;

  // Inicializar elementos
  videoElement = section.querySelector('#scannerVideo');
  const cameraPlaceholder = section.querySelector('#cameraPlaceholder');
  const cameraError = section.querySelector('#cameraError');
  const requestCameraBtn = section.querySelector('#requestCameraBtn');
  const retryCameraBtn = section.querySelector('#retryCameraBtn');
  const toggleTorchBtn = section.querySelector('#toggleTorchBtn');
  const manualEntryBtn = section.querySelector('#manualEntryBtn');
  const manualEntryDialog = section.querySelector('#manualEntryDialog');
  const manualCodeInput = section.querySelector('#manualCode');
  const manualConfirmBtn = section.querySelector('#manualConfirmBtn');
  const scanResultSection = section.querySelector('#scanResult');
  const resultCode = section.querySelector('#resultCode');
  const resultType = section.querySelector('#resultType');
  const buscarProductoBtn = section.querySelector('#buscarProductoBtn');
  const escanearOtroBtn = section.querySelector('#escanearOtroBtn');
  const escanearOtroBtn2 = section.querySelector('#escanearOtroBtn2');
  const productoResultadoSection = section.querySelector('#productoResultado');
  const productoCard = section.querySelector('#productoCard');
  const agregarIngresoBtn = section.querySelector('#agregarIngresoBtn');

  // Event listeners
  requestCameraBtn?.addEventListener('click', () => startCamera());
  retryCameraBtn?.addEventListener('click', () => startCamera());
  toggleTorchBtn?.addEventListener('click', toggleTorch);
  manualEntryBtn?.addEventListener('click', () => manualEntryDialog.showModal());
  manualEntryDialog?.addEventListener('close', () => {
    if (manualEntryDialog.returnValue === 'confirm') {
      handleManualCode(manualCodeInput.value.trim());
    }
    manualCodeInput.value = '';
    section.querySelector('#manualCodeError').textContent = '';
  });
  buscarProductoBtn?.addEventListener('click', () => buscarProducto(lastScannedCode));
  escanearOtroBtn?.addEventListener('click', resetScanner);
  escanearOtroBtn2?.addEventListener('click', resetScanner);
  agregarIngresoBtn?.addEventListener('click', () => navigate('#/ingreso'));

  // Validación ingreso manual
  manualCodeInput?.addEventListener('input', (e) => {
    e.target.value = e.target.value.replace(/\D/g, '').slice(0, 14);
    manualConfirmBtn.disabled = e.target.value.length < 8;
  });

  // Iniciar cámara automáticamente
  await startCamera();

  // Cleanup function
  const cleanup = () => {
    stopCamera();
    if (zxingReader) {
      zxingReader.reset();
      zxingReader = null;
    }
    barcodeDetector = null;
    isScanning = false;
  };

  // Guardar cleanup en el elemento para que el router lo llame al salir
  section._cleanup = cleanup;

  return section;
}

/**
 * Inicia la cámara y el escaneo
 */
async function startCamera() {
  const cameraPlaceholder = document.querySelector('#cameraPlaceholder');
  const cameraError = document.querySelector('#cameraError');
  const toggleTorchBtn = document.querySelector('#toggleTorchBtn');

  cameraPlaceholder?.classList.add('hidden');
  cameraError?.classList.add('hidden');

  try {
    // Solicitar permiso con explicación
    stream = await navigator.mediaDevices.getUserMedia({
      video: {
        facingMode: 'environment', // Cámara trasera
        width: { ideal: 1280 },
        height: { ideal: 720 },
        torch: false
      }
    });

    videoElement.srcObject = stream;
    await videoElement.play();

    // Detectar capacidades de linterna
    const track = stream.getVideoTracks()[0];
    const capabilities = track.getCapabilities();
    if (capabilities.torch) {
      toggleTorchBtn.disabled = false;
    }

    // Inicializar detector de códigos
    await initBarcodeDetection();

    isScanning = true;
    scanLoop();

  } catch (err) {
    console.error('[Escanear] Error iniciando cámara:', err);
    showCameraError(err.message);
  }
}

/**
 * Inicializa BarcodeDetector nativo o fallback a @zxing/browser
 */
async function initBarcodeDetection() {
  // Verificar soporte nativo BarcodeDetector
  if ('BarcodeDetector' in window) {
    try {
      barcodeDetector = new BarcodeDetector({
        formats: ['ean_13', 'ean_8', 'upc_a', 'upc_e', 'code_128', 'code_39', 'qr_code']
      });
      console.log('[Escanear] Usando BarcodeDetector nativo');
      return;
    } catch (err) {
      console.warn('[Escanear] BarcodeDetector nativo falló, usando fallback:', err);
    }
  }

  // Fallback a @zxing/browser
  try {
    const { BrowserMultiFormatReader } = await import('@zxing/browser');
    zxingReader = new BrowserMultiFormatReader();
    console.log('[Escanear] Usando @zxing/browser');
  } catch (err) {
    console.error('[Escanear] Error cargando @zxing/browser:', err);
    showToast('No se pudo inicializar el escáner. Usa ingreso manual.', 'error');
  }
}

/**
 * Loop de escaneo continuo
 */
async function scanLoop() {
  if (!isScanning || !videoElement || videoElement.readyState !== videoElement.HAVE_ENOUGH_DATA) {
    if (isScanning) requestAnimationFrame(scanLoop);
    return;
  }

  try {
    let result = null;

    if (barcodeDetector) {
      // BarcodeDetector nativo
      const barcodes = await barcodeDetector.detect(videoElement);
      if (barcodes.length > 0) {
        result = barcodes[0].rawValue;
      }
    } else if (zxingReader) {
      // @zxing/browser
      try {
        const zxingResult = await zxingReader.decodeOnce(videoElement);
        if (zxingResult) {
          result = zxingResult.getText();
        }
      } catch (zxingErr) {
        // No se encontró código en este frame, continuar
      }
    }

    if (result && !scanCooldown && result !== lastScannedCode) {
      onBarcodeDetected(result);
    }

  } catch (err) {
    console.warn('[Escanear] Error en scanLoop:', err);
  }

  if (isScanning) {
    requestAnimationFrame(scanLoop);
  }
}

/**
 * Maneja código de barras detectado
 * @param {string} code
 */
function onBarcodeDetected(code) {
  // Cooldown para evitar lecturas múltiples
  scanCooldown = true;
  lastScannedCode = code;
  setTimeout(() => { scanCooldown = false; }, 2000);

  // Vibración háptica si está disponible
  if (navigator.vibrate) {
    navigator.vibrate(100);
  }

  // Mostrar resultado
  const scanResultSection = document.querySelector('#scanResult');
  const resultCode = document.querySelector('#resultCode');
  const resultType = document.querySelector('#resultType');
  const productoResultadoSection = document.querySelector('#productoResultado');

  resultCode.textContent = code;
  resultType.textContent = `Formato: ${detectBarcodeFormat(code)}`;
  scanResultSection.classList.remove('hidden');
  productoResultadoSection.classList.add('hidden');

  // Auto-buscar producto
  buscarProducto(code);
}

/**
 * Detecta formato aproximado del código
 */
function detectBarcodeFormat(code) {
  if (/^\d{13}$/.test(code)) return 'EAN-13';
  if (/^\d{8}$/.test(code)) return 'EAN-8';
  if (/^\d{12}$/.test(code)) return 'UPC-A';
  if (/^\d{7,8}$/.test(code)) return 'UPC-E';
  if (/^[A-Z0-9]{10,}$/.test(code)) return 'Code-128';
  return 'Desconocido';
}

/**
 * Busca producto por código de barras
 */
async function buscarProducto(code) {
  const buscarProductoBtn = document.querySelector('#buscarProductoBtn');
  const productoResultadoSection = document.querySelector('#productoResultado');
  const productoCard = document.querySelector('#productoCard');

  buscarProductoBtn.disabled = true;
  buscarProductoBtn.textContent = 'Buscando...';

  try {
    const result = await api.get(`/scan/${encodeURIComponent(code)}`);

    if (result.tipo === 'Variante') {
      productoCard.innerHTML = `
        <div class="producto-info">
          <h3>${escapeHtml(result.productoNombre)}</h3>
          <p class="producto-variante">${escapeHtml(result.varianteNombre)}</p>
          <div class="producto-detalles">
            <span class="detalle"><strong>Talle:</strong> ${escapeHtml(result.talle || '—')}</span>
            <span class="detalle"><strong>Color:</strong> ${escapeHtml(result.color || '—')}</span>
            <span class="detalle"><strong>Stock:</strong> ${result.stockActual}</span>
            <span class="detalle precio"><strong>Precio:</strong> ${formatCurrency(result.precioFinal)}</span>
          </div>
        </div>
      `;
    } else if (result.tipo === 'Producto') {
      productoCard.innerHTML = `
        <div class="producto-info">
          <h3>${escapeHtml(result.productoNombre)}</h3>
          <p class="producto-variante">Producto simple (sin variantes)</p>
          <div class="producto-detalles">
            <span class="detalle"><strong>Stock:</strong> ${result.stockActual}</span>
            <span class="detalle precio"><strong>Precio:</strong> ${formatCurrency(result.precioFinal)}</span>
          </div>
        </div>
      `;
    } else if (result.tipo === 'Balanza') {
      productoCard.innerHTML = `
        <div class="producto-info">
          <h3>${escapeHtml(result.productoNombre)}</h3>
          <p class="producto-variante">Producto por peso</p>
          <div class="producto-detalles">
            <span class="detalle"><strong>Peso:</strong> ${result.cantidadKg} kg</span>
            <span class="detalle"><strong>Importe:</strong> ${formatCurrency(result.importe)}</span>
            <span class="detalle precio"><strong>Precio/kg:</strong> ${formatCurrency(result.precioFinal)}</span>
          </div>
        </div>
      `;
    } else {
      throw new Error(result.errorMessage || 'Producto no encontrado');
    }

    productoResultadoSection.classList.remove('hidden');

  } catch (err) {
    productoCard.innerHTML = `
      <div class="producto-error">
        <span class="error-icon" aria-hidden="true">❌</span>
        <p>Producto no encontrado: ${escapeHtml(err.message)}</p>
        <p class="hint">¿Querés crearlo? Ve a <a href="#/productos">Productos</a>.</p>
      </div>
    `;
    productoResultadoSection.classList.remove('hidden');
  } finally {
    buscarProductoBtn.disabled = false;
    buscarProductoBtn.textContent = 'Buscar producto';
  }
}

/**
 * Maneja código ingresado manualmente
 */
function handleManualCode(code) {
  if (!code || code.length < 8) {
    const errorEl = document.querySelector('#manualCodeError');
    errorEl.textContent = 'El código debe tener al menos 8 dígitos';
    return;
  }
  onBarcodeDetected(code);
}

/**
 * Reinicia el escáner para otro código
 */
function resetScanner() {
  const scanResultSection = document.querySelector('#scanResult');
  const productoResultadoSection = document.querySelector('#productoResultado');
  lastScannedCode = null;

  scanResultSection.classList.add('hidden');
  productoResultadoSection.classList.add('hidden');
}

/**
 * Alterna linterna
 */
async function toggleTorch() {
  if (!stream) return;
  const track = stream.getVideoTracks()[0];
  try {
    const capabilities = track.getCapabilities();
    if (capabilities.torch) {
      const settings = track.getSettings();
      await track.applyConstraints({ advanced: [{ torch: !settings.torch }] });
    }
  } catch (err) {
    console.warn('[Escanear] Error toggle torch:', err);
  }
}

/**
 * Muestra error de cámara
 */
function showCameraError(message) {
  const cameraPlaceholder = document.querySelector('#cameraPlaceholder');
  const cameraError = document.querySelector('#cameraError');
  const errorMsg = document.querySelector('#cameraErrorMsg');

  cameraPlaceholder.classList.add('hidden');
  errorMsg.textContent = message.includes('Permission') || message.includes('denied')
    ? 'Permiso de cámara denegado. Habilitalo en la configuración del navegador.'
    : `Error: ${message}`;
  cameraError.classList.remove('hidden');
}

/**
 * Detiene la cámara y libera recursos
 */
function stopCamera() {
  isScanning = false;

  if (stream) {
    stream.getTracks().forEach(track => track.stop());
    stream = null;
  }

  if (videoElement) {
    videoElement.srcObject = null;
  }

  if (zxingReader) {
    zxingReader.reset();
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

export default { renderEscanear };