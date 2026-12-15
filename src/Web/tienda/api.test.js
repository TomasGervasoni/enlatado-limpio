import { describe, it, expect } from 'vitest';
import { aPascal } from './api.js';

describe('aPascal', () => {
  it('pasa las claves del servidor (camelCase) a las que lee la tienda (PascalCase), también anidadas', () => {
    expect(aPascal({ data: [{ id: 1, nombre: 'Taza', variantes: [{ stockActual: 2 }] }], totalItems: 1 }))
      .toEqual({ Data: [{ Id: 1, Nombre: 'Taza', Variantes: [{ StockActual: 2 }] }], TotalItems: 1 });
  });
  it('deja pasar valores que no son objetos', () => {
    expect(aPascal(null)).toBeNull();
    expect(aPascal('x')).toBe('x');
  });
});
