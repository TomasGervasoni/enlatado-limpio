/**
 * checkout.js — Página de checkout (datos mínimos del comprador validados)
 * Sin login requerido. Valida: nombre, email, teléfono, dirección.
 * Crea pedido + reservas → preferencia MP → redirige a MP
 */

import { pedidosApi, EstadoPedido } from '../api.js';
import { cart, formatPrice } from '../cart.js';
import { toast } from '../toast.js';
import { navigate } from '../router.js';
import { createCountdownElement, destroyCountdownElement } from '../countdown.js';

let countdownElement = null;
let countdownTimer = null;
let reservaVenceUtc = null;
let currentPedidoId = null;

/**
 * Renderiza la página de checkout
 * @returns {HTMLElement}
 */
export function createCheckoutPage() {
  const section = document.createElement('section');
  section.className = 'checkout-page';
  section.setAttribute('aria-label', 'Finalizar compra');
  
  section.innerHTML = `
    <header class="checkout-header">
      <h1>Finalizar compra</h1>
    </header>
    
    <main class="checkout-main">
      <div class="checkout-steps" role="navigation" aria-label="Pasos del checkout">
        <ol>
          <li class="step active" data-step="1"><span>1</span> Carrito</li>
          <li class="step active" data-step="2"><span>2</span> Datos</li>
          <li class="step" data-step="3"><span>3</span> Pago</li>
          <li class="step" data-step="4"><span>4</span> Confirmación</li>
        </ol>
      </div>
      
      <div class="checkout-grid">
        <!-- Columna izquierda: Formulario -->
        <section class="checkout-formulario" aria-labelledby="datos-title">
          <h2 id="datos-title">Datos del comprador</h2>
          
          <form id="checkout-form" class="checkout-form" novalidate>
            <div class="form-row">
              <div class="form-group">
                <label for="nombre">Nombre completo *</label>
                <input type="text" id="nombre" name="nombre" required autocomplete="name" maxlength="150" aria-describedby="nombre-error">
                <span id="nombre-error" class="form-error" aria-live="polite"></span>
              </div>
              <div class="form-group">
                <label for="email">Email *</label>
                <input type="email" id="email" name="email" required autocomplete="email" maxlength="200" aria-describedby="email-error">
                <span id="email-error" class="form-error" aria-live="polite"></span>
              </div>
            </div>
            
            <div class="form-row">
              <div class="form-group">
                <label for="telefono">Teléfono *</label>
                <input type="tel" id="telefono" name="telefono" required autocomplete="tel" maxlength="50" placeholder="+54 9 11 1234-5678" aria-describedby="telefono-error">
                <span id="telefono-error" class="form-error" aria-live="polite"></span>
              </div>
            </div>
            
            <div class="form-group">
              <label for="direccion">Dirección de envío *</label>
              <input type="text" id="direccion" name="direccion" required autocomplete="street-address" maxlength="300" placeholder="Calle, número, piso, depto" aria-describedby="direccion-error">
              <span id="direccion-error" class="form-error" aria-live="polite"></span>
            </div>
            
            <div class="form-row">
              <div class="form-group">
                <label for="localidad">Localidad *</label>
                <input type="text" id="localidad" name="localidad" required autocomplete="address-level2" maxlength="100" aria-describedby="localidad-error">
                <span id="localidad-error" class="form-error" aria-live="polite"></span>
              </div>
              <div class="form-group">
                <label for="provincia">Provincia *</label>
                <select id="provincia" name="provincia" required autocomplete="address-level1" aria-describedby="provincia-error">
                  <option value="">Seleccioná...</option>
                  <option>Buenos Aires</option>
                  <option>CABA</option>
                  <option>Catamarca</option>
                  <option>Chaco</option>
                  <option>Chubut</option>
                  <option>Córdoba</option>
                  <option>Corrientes</option>
                  <option>Entre Ríos</option>
                  <option>Formosa</option>
                  <option>Jujuy</option>
                  <option>La Pampa</option>
                  <option>La Rioja</option>
                  <option>Mendoza</option>
                  <option>Misiones</option>
                  <option>Neuquén</option>
                  <option>Río Negro</option>
                  <option>Salta</option>
                  <option>San Juan</option>
                  <option>San Luis</option>
                  <option>Santa Cruz</option>
                  <option>Santa Fe</option>
                  <option>Santiago del Estero</option>
                  <option>Tierra del Fuego</option>
                  <option>Tucumán</option>
                </select>
                <span id="provincia-error" class="form-error" aria-live="polite"></span>
              </div>
            </div>
            
            <div class="form-group">
              <label for="codigoPostal">Código postal *</label>
              <input type="text" id="codigoPostal" name="codigoPostal" required autocomplete="postal-code" maxlength="10" pattern="[0-9]{4,8}" placeholder="Ej: 1000, 1406, 5000" aria-describedby="cp-error">
              <span id="cp-error" class="form-error" aria-live="polite"></span>
            </div>
            
            <div class="form-group">
              <label for="comentario">Comentario (opcional)</label>
              <textarea id="comentario" name="comentario" maxlength="500" rows="3" placeholder="Referencias, horarios de entrega, etc."></textarea>
            </div>
            
            <div class="form-actions">
              <button type="submit" class="btn btn-primary btn-block btn-continuar" disabled>
                <span class="btn-text">Continuar al pago</span>
                <span class="btn-loading" hidden><span class="spinner" aria-hidden="true"></span> Procesando...</span>
              </button>
            </div>
          </form>
        </section>
        
        <!-- Columna derecha: Resumen + Countdown -->
        <aside class="checkout-resumen" aria-labelledby="resumen-title">
          <h2 id="resumen-title">Resumen del pedido</h2>
          
          <div class="resumen-items" role="list" aria-label="Items del pedido"></div>
          
          <dl class="resumen-totales">
            <div><dt>Subtotal</dt><dd class="resumen-subtotal">$0</dd></div>
            <div><dt>Envío</dt><dd class="resumen-envio">A confirmar</dd></div>
            <div class="total"><dt>Total a pagar</dt><dd class="resumen-total">$0</dd></div>
          </dl>
          
          <!-- Countdown de reserva -->
          <div id="countdown-container" class="countdown-container" hidden></div>
          
          <p class="resumen-aviso" hidden>
            <span aria-hidden="true">⏱</span>
            <strong>Tu stock está reservado por 15 minutos.</strong> Completá el pago antes de que expire.
          </p>
        </aside>
      </div>
    </main>
  `;
  
  const form = section.querySelector('#checkout-form');
  const submitBtn = section.querySelector('.btn-continuar');
  const btnText = submitBtn.querySelector('.btn-text');
  const btnLoading = submitBtn.querySelector('.btn-loading');
  const itemsContainer = section.querySelector('.resumen-items');
  const subtotalEl = section.querySelector('.resumen-subtotal');
  const totalEl = section.querySelector('.resumen-total');
  const countdownContainer = section.querySelector('#countdown-container');
  const avisoReserva = section.querySelector('.resumen-aviso');
  
  // Validación en tiempo real
  const inputs = form.querySelectorAll('input[required], select[required]');
  inputs.forEach(input => {
    input.addEventListener('blur', () => validateField(input));
    input.addEventListener('input', () => {
      if (input.classList.contains('invalid')) validateField(input);
      checkFormValidity();
    });
  });
  
  // Renderizar items del carrito
  renderResumen();
  
  // Suscribirse a cambios del carrito (por si se modifica desde otra pestaña)
  const unsubscribeCart = cart.subscribe(renderResumen);
  
  // Envío del formulario
  form.addEventListener('submit', async (e) => {
    e.preventDefault();
    if (!checkFormValidity()) return;
    
    await procesarCheckout();
  });
  
  // Cleanup
  section._cleanup = () => {
    unsubscribeCart();
    destroyCountdownTimer();
  };
  
  return section;
  
  function validateField(input) {
    const errorEl = document.getElementById(`${input.id}-error`);
    let message = '';
    
    if (!input.value.trim()) {
      message = 'Este campo es obligatorio';
    } else if (input.type === 'email' && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(input.value)) {
      message = 'Email inválido';
    } else if (input.type === 'tel' && !/^[\d\s+\-()]{8,}$/.test(input.value)) {
      message = 'Teléfono inválido (mín 8 dígitos)';
    } else if (input.id === 'codigoPostal' && !/^\d{4,8}$/.test(input.value)) {
      message = 'Código postal inválido (4-8 dígitos)';
    }
    
    if (message) {
      input.classList.add('invalid');
      input.setAttribute('aria-invalid', 'true');
      if (errorEl) errorEl.textContent = message;
    } else {
      input.classList.remove('invalid');
      input.removeAttribute('aria-invalid');
      if (errorEl) errorEl.textContent = '';
    }
    
    return !message;
  }
  
  function checkFormValidity() {
    let valid = true;
    inputs.forEach(input => {
      if (!validateField(input)) valid = false;
    });
    submitBtn.disabled = !valid;
    return valid;
  }
  
  function renderResumen() {
    const items = cart.getItems();
    const total = cart.getTotal();
    
    itemsContainer.innerHTML = '';
    for (const item of items) {
      const div = document.createElement('div');
      div.className = 'resumen-item';
      div.setAttribute('role', 'listitem');
      const varianteTexto = item.varianteNombre ? ` — ${item.varianteNombre}` : '';
      div.innerHTML = `
        <span class="resumen-item-nombre">${escapeHtml(item.productoNombre)}${varianteTexto}</span>
        <span class="resumen-item-cantidad">${item.cantidad} × ${formatPrice(item.precioUnitario)}</span>
      `;
      itemsContainer.appendChild(div);
    }
    
    subtotalEl.textContent = formatPrice(total);
    totalEl.textContent = formatPrice(total);
  }
  
  async function procesarCheckout() {
    // UI loading
    submitBtn.disabled = true;
    btnText.hidden = true;
    btnLoading.hidden = false;
    
    try {
      // 1. Preparar items para el backend
      const checkoutItems = cart.toCheckoutItems();
      
      // 2. Iniciar checkout (crea Pedido + ReservasStock)
      const checkoutResponse = await pedidosApi.iniciarCheckout(checkoutItems);
      
      currentPedidoId = checkoutResponse.PedidoId;
      reservaVenceUtc = checkoutResponse.VenceUtc;
      
      // 3. Crear preferencia MercadoPago
      const mpResponse = await pedidosApi.crearPreferenciaMP(currentPedidoId);
      
      // 4. Mostrar countdown y aviso
      startCountdown(reservaVenceUtc, countdownContainer);
      avisoReserva.hidden = false;
      
      // 5. Guardar datos del comprador en sessionStorage para la página de vuelta
      const compradorData = {
        nombre: form.nombre.value.trim(),
        email: form.email.value.trim(),
        telefono: form.telefono.value.trim(),
        direccion: form.direccion.value.trim(),
        localidad: form.localidad.value.trim(),
        provincia: form.provincia.value,
        codigoPostal: form.codigoPostal.value.trim(),
        comentario: form.comentario.value.trim()
      };
      sessionStorage.setItem('tienda_comprador', JSON.stringify(compradorData));
      sessionStorage.setItem('tienda_pedido_id', currentPedidoId.toString());
      
      // 6. Redirigir a MercadoPago
      // Usar init_point de producción; en desarrollo sandbox_init_point
      const initPoint = mpResponse.InitPoint || mpResponse.SandboxInitPoint;
      if (initPoint) {
        toast.success('Redirigiendo a MercadoPago...');
        // Pequeña demora para que el usuario vea el mensaje
        setTimeout(() => {
          window.location.href = initPoint;
        }, 1000);
      } else {
        throw new Error('No se obtuvo URL de pago de MercadoPago');
      }
      
    } catch (error) {
      console.error('Error en checkout:', error);
      destroyCountdownTimer();
      avisoReserva.hidden = true;
      toast.error(error.message || 'No se pudo iniciar el pago. Intentá de nuevo.');
    } finally {
      submitBtn.disabled = false;
      btnText.hidden = false;
      btnLoading.hidden = true;
    }
  }
  
  function startCountdown(venceUtc, container) {
    destroyCountdownTimer();
    
    const timerEl = createCountdownElement({
      venceUtc,
      className: 'checkout-countdown',
      onEnd: () => {
        avisoReserva.hidden = true;
        toast.error('La reserva de stock expiró. Volvé a intentarlo.');
        // Opcional: cancelar pedido automáticamente
        if (currentPedidoId) {
          pedidosApi.cancelar(currentPedidoId).catch(console.error);
        }
      }
    });
    
    container.innerHTML = '';
    container.appendChild(timerEl);
    container.hidden = false;
    countdownElement = timerEl;
    countdownTimer = timerEl._timer;
  }
  
  function destroyCountdownTimer() {
    if (countdownElement) {
      destroyCountdownElement(countdownElement);
      countdownElement = null;
      countdownTimer = null;
    }
    const container = document.getElementById('countdown-container');
    if (container) container.hidden = true;
  }
}

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}