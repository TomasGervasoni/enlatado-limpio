/**
 * countdown.js — Cuenta regresiva para reserva de stock (15 min)
 * Muestra mm:ss y avisa cuando queda poco tiempo.
 * 
 * Uso:
 *   const timer = createCountdown(venceUtc, onTick, onEnd);
 *   timer.start();
 *   // ...
 *   timer.stop();
 */

export function createCountdown(venceUtc, onTick, onEnd) {
  let intervalId = null;
  let warned = false; // Para avisar una vez cuando queda 1 min
  
  function tick() {
    const ahora = new Date();
    const fin = new Date(venceUtc);
    const diffMs = fin - ahora;
    
    if (diffMs <= 0) {
      stop();
      onTick({ finished: true, minutes: 0, seconds: 0, totalSeconds: 0 });
      if (onEnd) onEnd();
      return;
    }
    
    const totalSeconds = Math.ceil(diffMs / 1000);
    const minutes = Math.floor(totalSeconds / 60);
    const seconds = totalSeconds % 60;
    
    // Avisar una vez cuando queda 1 minuto
    if (!warned && totalSeconds <= 60) {
      warned = true;
      onTick({ warned: true, minutes, seconds, totalSeconds });
    } else {
      onTick({ minutes, seconds, totalSeconds });
    }
  }
  
  function start() {
    if (intervalId) return;
    tick(); // Ejecutar inmediatamente
    intervalId = setInterval(tick, 1000);
  }
  
  function stop() {
    if (intervalId) {
      clearInterval(intervalId);
      intervalId = null;
    }
  }
  
  function reset(newVenceUtc) {
    stop();
    if (newVenceUtc) {
      venceUtc = newVenceUtc;
    }
    warned = false;
    start();
  }
  
  return { start, stop, reset, tick };
}

/**
 * Formatea mm:ss para mostrar
 * @param {number} minutes 
 * @param {number} seconds 
 * @returns {string}
 */
export function formatCountdown(minutes, seconds) {
  return `${String(minutes).padStart(2, '0')}:${String(seconds).padStart(2, '0')}`;
}

/**
 * Crea elemento visual de cuenta regresiva
 * @param {Object} opts - { venceUtc, onEnd, className }
 * @returns {HTMLElement}
 */
export function createCountdownElement({ venceUtc, onEnd, className = '' }) {
  const container = document.createElement('div');
  container.className = `countdown-timer ${className}`.trim();
  container.setAttribute('role', 'timer');
  container.setAttribute('aria-live', 'polite');
  container.setAttribute('aria-label', 'Tiempo restante para completar el pago');
  
  const label = document.createElement('span');
  label.className = 'countdown-label';
  label.textContent = 'Tu reserva expira en: ';
  
  const time = document.createElement('span');
  time.className = 'countdown-time';
  time.textContent = '15:00';
  
  container.append(label, time);
  
  const timer = createCountdown(venceUtc, ({ finished, warned, minutes, seconds }) => {
    time.textContent = formatCountdown(minutes, seconds);
    
    if (finished) {
      container.classList.add('finished');
      time.textContent = '00:00';
      label.textContent = 'Reserva expirada: ';
    } else if (warned) {
      container.classList.add('warning');
    }
  }, onEnd);
  
  // Guardar referencia para cleanup
  container._timer = timer;
  timer.start();
  
  return container;
}

/**
 * Limpia un elemento de cuenta regresiva
 * @param {HTMLElement} element 
 */
export function destroyCountdownElement(element) {
  if (element._timer) {
    element._timer.stop();
    element._timer = null;
  }
}