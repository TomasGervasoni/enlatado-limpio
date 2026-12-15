/**
 * countdown.test.js — Tests de cuenta regresiva 15 min para reserva
 */

import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { createCountdown, formatCountdown, createCountdownElement, destroyCountdownElement } from './countdown.js';

describe('countdown.js — Cuenta regresiva reserva stock', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    document.body.innerHTML = '';
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.clearAllMocks();
  });

  describe('createCountdown', () => {
    it('llama onTick inmediatamente con tiempo restante', () => {
      const venceUtc = new Date(Date.now() + 15 * 60 * 1000).toISOString(); // 15 min futuro
      const onTick = vi.fn();
      const onEnd = vi.fn();
      
      const timer = createCountdown(venceUtc, onTick, onEnd);
      timer.start();
      
      expect(onTick).toHaveBeenCalledTimes(1);
      const tickData = onTick.mock.calls[0][0];
      expect(tickData.minutes).toBe(15);
      expect(tickData.seconds).toBe(0);
      expect(tickData.totalSeconds).toBe(15 * 60);
      expect(tickData.finished).toBeFalsy();
    });

    it('actualiza cada segundo', () => {
      const venceUtc = new Date(Date.now() + 15 * 60 * 1000).toISOString();
      const onTick = vi.fn();
      const timer = createCountdown(venceUtc, onTick);
      timer.start();
      
      // Avanzar 30 segundos (el timer dispara cada 1000ms)
      vi.advanceTimersByTime(30 * 1000);
      
      // initial + 30 ticks (uno por segundo)
      expect(onTick).toHaveBeenCalledTimes(31);
      const lastTick = onTick.mock.calls[30][0];
      expect(lastTick.totalSeconds).toBe(15 * 60 - 30);
      expect(lastTick.minutes).toBe(14);
      expect(lastTick.seconds).toBe(30);
    });

    it('llama onEnd cuando llega a 0', () => {
      const venceUtc = new Date(Date.now() + 5 * 1000).toISOString(); // 5 seg futuro
      const onTick = vi.fn();
      const onEnd = vi.fn();
      
      const timer = createCountdown(venceUtc, onTick, onEnd);
      timer.start();
      
      // Avanzar 6 segundos (pasar el final)
      vi.advanceTimersByTime(6 * 1000);
      
      expect(onEnd).toHaveBeenCalledTimes(1);
      const lastTick = onTick.mock.calls[onTick.mock.calls.length - 1][0];
      expect(lastTick.finished).toBe(true);
    });

    it('advierte cuando queda 1 minuto (warned: true)', () => {
      const venceUtc = new Date(Date.now() + 70 * 1000).toISOString(); // 70 seg futuro
      const onTick = vi.fn();
      const timer = createCountdown(venceUtc, onTick);
      timer.start();
      
      // Avanzar 15 segundos (queda 55 seg -> warned)
      vi.advanceTimersByTime(15 * 1000);
      
      const warnedTick = onTick.mock.calls.find(call => call[0].warned === true);
      expect(warnedTick).toBeDefined();
      expect(warnedTick[0].totalSeconds).toBeLessThanOrEqual(60);
    });

    it('stop detiene el timer', () => {
      const venceUtc = new Date(Date.now() + 15 * 60 * 1000).toISOString();
      const onTick = vi.fn();
      const timer = createCountdown(venceUtc, onTick);
      timer.start();
      
      timer.stop();
      vi.advanceTimersByTime(5 * 1000);
      
      expect(onTick).toHaveBeenCalledTimes(1); // Solo el inicial
    });

    it('reset reinicia con nueva fecha', () => {
      const venceUtc = new Date(Date.now() + 15 * 60 * 1000).toISOString();
      const onTick = vi.fn();
      const timer = createCountdown(venceUtc, onTick);
      timer.start();
      
      const newVence = new Date(Date.now() + 10 * 60 * 1000).toISOString();
      timer.reset(newVence);
      
      expect(onTick).toHaveBeenCalledTimes(2); // inicial + reset
      const lastTick = onTick.mock.calls[1][0];
      expect(lastTick.minutes).toBe(10);
    });
  });

  describe('formatCountdown', () => {
    it('formatea mm:ss con padding', () => {
      expect(formatCountdown(15, 0)).toBe('15:00');
      expect(formatCountdown(14, 30)).toBe('14:30');
      expect(formatCountdown(1, 5)).toBe('01:05');
      expect(formatCountdown(0, 0)).toBe('00:00');
      expect(formatCountdown(0, 59)).toBe('00:59');
    });
  });

  describe('createCountdownElement', () => {
    it('crea elemento DOM con countdown', () => {
      const venceUtc = new Date(Date.now() + 15 * 60 * 1000).toISOString();
      const onEnd = vi.fn();
      
      const element = createCountdownElement({ venceUtc, onEnd });
      
      expect(element).toBeInstanceOf(HTMLElement);
      expect(element.className).toContain('countdown-timer');
      expect(element.getAttribute('role')).toBe('timer');
      expect(element.getAttribute('aria-live')).toBe('polite');
      
      const timeEl = element.querySelector('.countdown-time');
      expect(timeEl).toBeTruthy();
      expect(timeEl.textContent).toBe('15:00');
      
      const labelEl = element.querySelector('.countdown-label');
      expect(labelEl.textContent).toBe('Tu reserva expira en: ');
      
      destroyCountdownElement(element);
    });

    it('agrega clase warning cuando queda poco', () => {
      const venceUtc = new Date(Date.now() + 50 * 1000).toISOString();
      const onEnd = vi.fn();
      
      const element = createCountdownElement({ venceUtc, onEnd });
      
      // Avanzar 5 segundos para disparar warned
      vi.advanceTimersByTime(5 * 1000);
      
      expect(element.classList.contains('warning')).toBe(true);
      
      destroyCountdownElement(element);
    });

    it('agrega clase finished cuando expira', () => {
      const venceUtc = new Date(Date.now() + 5 * 1000).toISOString();
      const onEnd = vi.fn();
      
      const element = createCountdownElement({ venceUtc, onEnd });
      
      // Avanzar 6 segundos
      vi.advanceTimersByTime(6 * 1000);
      
      expect(element.classList.contains('finished')).toBe(true);
      expect(element.querySelector('.countdown-label').textContent).toBe('Reserva expirada: ');
      expect(element.querySelector('.countdown-time').textContent).toBe('00:00');
      expect(onEnd).toHaveBeenCalled();
      
      destroyCountdownElement(element);
    });
  });

  describe('destroyCountdownElement', () => {
    it('limpia timer y remueve referencia', () => {
      const venceUtc = new Date(Date.now() + 15 * 60 * 1000).toISOString();
      const element = createCountdownElement({ venceUtc });
      
      expect(element._timer).toBeTruthy();
      
      destroyCountdownElement(element);
      
      expect(element._timer).toBeNull();
    });
  });
});