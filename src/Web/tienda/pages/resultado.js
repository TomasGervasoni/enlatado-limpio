/**
 * resultado.js — Páginas de vuelta de MercadoPago (aprobado/pendiente/rechazado)
 * CONSULTA EL ESTADO REAL AL BACKEND (nunca confía en parámetros de la URL)
 * Muestra información según el estado real del pedido
 */

import { pedidosApi, EstadoPedido, EstadoPedidoLabel, EstadoPedidoColor } from '../api.js';
import { cart } from '../cart.js';
import { toast } from '../toast.js';
import { navigate, getCurrentRoute } from '../router.js';
import { formatPrice } from '../cart.js';

/**
 * Renderiza la página de resultado según el estado esperado
 * @param {string} estadoEsperado - 'aprobado' | 'pendiente' | 'rechazado'
 * @returns {HTMLElement}
 */
export function createResultadoPage(estadoEsperado) {
  const section = document.createElement('section');
  section.className = `resultado-page resultado-${estadoEsperado}`;
  section.setAttribute('aria-label', `Pago ${estadoEsperado}`);
  
  const titulos = {
    aprobado: '¡Pago aprobado! ✓',
    pendiente: 'Pago pendiente ⏳',
    rechazado: 'Pago rechazado ✕'
  };
  
  const iconos = {
    aprobado: '✅',
    pendiente: '⏳',
    rechazado: '❌'
  };
  
  const mensajes = {
    aprobado: 'Tu pago fue aprobado. El pedido está confirmado y se está preparando.',
    pendiente: 'Tu pago está pendiente de confirmación. Esto puede tardar unos minutos.',
    rechazado: 'Tu pago fue rechazado o cancelado. La reserva de stock se liberó.'
  };
  
  section.innerHTML = `
    <header class="resultado-header">
      <h1>${titulos[estadoEsperado]}</h1>
    </header>
    
    <main class="resultado-main">
      <div class="resultado-cargando" hidden>
        <div class="spinner" aria-hidden="true"></div>
        <p>Consultando estado real del pedido...</p>
      </div>
      
      <div class="resultado-error" hidden>
        <div class="error-icon" aria-hidden="true">⚠️</div>
        <p>No se pudo verificar el estado del pedido</p>
        <button class="btn btn-primary" data-action="retry">Reintentar</button>
        <a href="#/" class="btn btn-secondary">Volver al catálogo</a>
      </div>
      
      <article class="resultado-contenido" hidden>
        <div class="resultado-estado">
          <span class="estado-icon" aria-hidden="true">${iconos[estadoEsperado]}</span>
          <div class="estado-info">
            <p class="estado-mensaje">${mensajes[estadoEsperado]}</p>
            <p class="estado-detalle" aria-live="polite"></p>
          </div>
        </div>
        
        <div class="resultado-pedido" hidden>
          <h2>Detalle del pedido</h2>
          <dl class="pedido-datos">
            <div><dt>N° de pedido</dt><dd class="pedido-numero"></dd></div>
            <div><dt>Estado real</dt><dd class="pedido-estado-real"></dd></div>
            <div><dt>Total</dt><dd class="pedido-total"></dd></div>
            <div><dt>Fecha</dt><dd class="pedido-fecha"></dd></div>
          </dl>
          
          <div class="pedido-items" role="list" aria-label="Productos del pedido"></div>
          
          <div class="pedido-comprador" hidden>
            <h3>Datos del comprador</h3>
            <dl class="comprador-datos"></dl>
          </div>
          
          <div class="pedido-acciones"></div>
        </div>
      </article>
    </main>
  `;
  
  const cargando = section.querySelector('.resultado-cargando');
  const error = section.querySelector('.resultado-error');
  const contenido = section.querySelector('.resultado-contenido');
  const estadoDetalle = section.querySelector('.estado-detalle');
  const pedidoNumero = section.querySelector('.pedido-numero');
  const pedidoEstadoReal = section.querySelector('.pedido-estado-real');
  const pedidoTotal = section.querySelector('.pedido-total');
  const pedidoFecha = section.querySelector('.pedido-fecha');
  const pedidoItems = section.querySelector('.pedido-items');
  const pedidoComprador = section.querySelector('.pedido-comprador');
  const compradorDatos = section.querySelector('.comprador-datos');
  const pedidoAcciones = section.querySelector('.pedido-acciones');
  
  error.querySelector('[data-action="retry"]').addEventListener('click', verificarEstado);
  
  // Obtener pedidoId de la query string
  const { query } = getCurrentRoute();
  const pedidoId = parseInt(query.pedidoId, 10);
  
  if (!pedidoId) {
    mostrarError('No se recibió ID de pedido. Volvé al catálogo e intentá de nuevo.');
    return section;
  }
  
  // Verificar estado al montar
  verificarEstado();
  
  return section;
  
  async function verificarEstado() {
    cargando.hidden = false;
    error.hidden = true;
    contenido.hidden = true;
    
    try {
      const pedido = await pedidosApi.obtenerEstado(pedidoId);
      renderResultado(pedido);
    } catch (err) {
      console.error('Error consultando pedido:', err);
      mostrarError(err.message || 'No se pudo consultar el estado. Intentá de nuevo.');
    }
  }
  
  function mostrarError(message) {
    cargando.hidden = true;
    error.hidden = false;
    error.querySelector('p').textContent = message;
  }
  
  function renderResultado(pedido) {
    cargando.hidden = false;
    contenido.hidden = false;
    
    // Actualizar mensaje según estado REAL del backend
    const estadoReal = pedido.Estado;
    const esAprobado = estadoReal === EstadoPedido.Confirmado;
    const esPendiente = estadoReal === EstadoPedido.Pendiente;
    const esRechazado = estadoReal === EstadoPedido.Cancelado || estadoReal === EstadoPedido.ADevolver;
    
    // Estado detalle
    estadoDetalle.innerHTML = `
      <strong>Estado real del pedido:</strong> 
      <span style="color: ${EstadoPedidoColor[estadoReal] || 'inherit'}">
        ${EstadoPedidoLabel[estadoReal] || estadoReal}
      </span>
    `;
    
    // Datos del pedido
    pedidoNumero.textContent = `#${pedido.PedidoId}`;
    pedidoEstadoReal.innerHTML = `<span style="color: ${EstadoPedidoColor[estadoReal] || 'inherit'}">${EstadoPedidoLabel[estadoReal] || estadoReal}</span>`;
    pedidoTotal.textContent = formatPrice(pedido.Total);
    pedidoFecha.textContent = formatDateTime(pedido.Creado);
    
    // Items del pedido
    pedidoItems.innerHTML = '';
    try {
      const items = JSON.parse(pedido.ItemsJson || '[]');
      for (const item of items) {
        const div = document.createElement('div');
        div.className = 'pedido-item';
        div.setAttribute('role', 'listitem');
        const varianteTexto = item.VarianteNombre ? ` — ${item.VarianteNombre}` : '';
        const subtotal = item.Cantidad * item.PrecioUnitario;
        div.innerHTML = `
          <span class="pedido-item-nombre">${escapeHtml(item.ProductoNombre)}${varianteTexto}</span>
          <span class="pedido-item-cantidad">${item.Cantidad} × ${formatPrice(item.PrecioUnitario)}</span>
          <span class="pedido-item-subtotal">${formatPrice(subtotal)}</span>
        `;
        pedidoItems.appendChild(div);
      }
    } catch (e) {
      console.warn('Error parseando ItemsJson:', e);
    }
    
    // Datos del comprador (de sessionStorage)
    const compradorData = getCompradorData();
    if (compradorData) {
      pedidoComprador.hidden = false;
      compradorDatos.innerHTML = `
        <div><dt>Nombre</dt><dd>${escapeHtml(compradorData.nombre)}</dd></div>
        <div><dt>Email</dt><dd>${escapeHtml(compradorData.email)}</dd></div>
        <div><dt>Teléfono</dt><dd>${escapeHtml(compradorData.telefono)}</dd></div>
        <div><dt>Dirección</dt><dd>${escapeHtml(compradorData.direccion)}, ${escapeHtml(compradorData.localidad)}, ${escapeHtml(compradorData.provincia)} ${escapeHtml(compradorData.codigoPostal)}</dd></div>
        ${compradorData.comentario ? `<div><dt>Comentario</dt><dd>${escapeHtml(compradorData.comentario)}</dd></div>` : ''}
      `;
    }
    
    // Acciones según estado
    renderAcciones(estadoReal, esAprobado, esPendiente, esRechazado);
  }
  
  function renderAcciones(estadoReal, esAprobado, esPendiente, esRechazado) {
    pedidoAcciones.innerHTML = '';
    
    if (esAprobado) {
      // Limpiar carrito y datos de sesión
      cart.clear();
      clearSessionData();
      
      pedidoAcciones.innerHTML = `
        <a href="#/" class="btn btn-primary btn-block">Volver al catálogo</a>
        <button class="btn btn-secondary btn-block" data-action="ver-pedidos">Ver mis pedidos</button>
      `;
      pedidoAcciones.querySelector('[data-action="ver-pedidos"]').addEventListener('click', () => {
        toast.info('Función "Ver mis pedidos" próximamente');
      });
      
    } else if (esPendiente) {
      pedidoAcciones.innerHTML = `
        <button class="btn btn-primary btn-block" data-action="reverificar">Verificar estado nuevamente</button>
        <a href="#/" class="btn btn-secondary btn-block">Seguir comprando</a>
      `;
      pedidoAcciones.querySelector('[data-action="reverificar"]').addEventListener('click', verificarEstado);
      
    } else if (esRechazado) {
      // Limpiar datos de sesión pero NO el carrito (para que pueda reintentar)
      clearSessionData();
      
      const mensajeExtra = estadoReal === EstadoPedido.ADevolver
        ? 'El pago llegó tarde y no había stock reservado. Contactanos para coordinar la devolución.'
        : 'La reserva de stock se liberó. Podés volver a intentarlo.';
      
      pedidoAcciones.innerHTML = `
        <p class="accion-mensaje">${mensajeExtra}</p>
        <a href="#/carrito" class="btn btn-primary btn-block">Volver al carrito</a>
        <a href="#/" class="btn btn-secondary btn-block">Seguir comprando</a>
      `;
    }
  }
  
  function getCompradorData() {
    try {
      const data = sessionStorage.getItem('tienda_comprador');
      return data ? JSON.parse(data) : null;
    } catch {
      return null;
    }
  }
  
  function clearSessionData() {
    sessionStorage.removeItem('tienda_comprador');
    sessionStorage.removeItem('tienda_pedido_id');
  }
}

function formatDateTime(isoString) {
  try {
    const date = new Date(isoString);
    return date.toLocaleString('es-AR', {
      day: '2-digit',
      month: '2-digit',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit'
    });
  } catch {
    return isoString;
  }
}

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}