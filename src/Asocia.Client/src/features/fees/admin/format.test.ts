import { describe, expect, it } from 'vitest'

import {
  formatAmountInput,
  formatConcept,
  parseAmount,
  todayIso,
} from '@/features/fees/admin/format'

describe('formatos de cuotas', () => {
  it('lee importes con coma, con punto y con separador de miles', () => {
    expect(parseAmount('12,50')).toBe(12.5)
    expect(parseAmount('12.50')).toBe(12.5)
    expect(parseAmount('1.234,56')).toBe(1234.56)
    expect(parseAmount(' 30 ')).toBe(30)
    expect(parseAmount('12,50 €')).toBe(12.5)
  })

  it('rechaza importes que no son números o tienen demasiados decimales', () => {
    expect(parseAmount('')).toBeNull()
    expect(parseAmount('abc')).toBeNull()
    expect(parseAmount('12,345')).toBeNull()
    expect(parseAmount('-5')).toBeNull()
  })

  it('escribe el importe con coma para el campo de texto', () => {
    expect(formatAmountInput(15)).toBe('15,00')
    expect(formatAmountInput(10.5)).toBe('10,50')
  })

  it('convierte el concepto neutro del mes en el nombre del idioma', () => {
    expect(formatConcept('2026-03', 'es')).toBe('Marzo 2026')
    expect(formatConcept('2026-03', 'ca')).toBe('Març 2026')
    expect(formatConcept('Derrama del tejado', 'es')).toBe('Derrama del tejado')
    expect(formatConcept('2026-13', 'es')).toBe('2026-13')
  })

  it('da la fecha de hoy como yyyy-MM-dd', () => {
    expect(todayIso()).toMatch(/^\d{4}-\d{2}-\d{2}$/)
  })
})
