import { formatDate, formatMoney, formatMonth, localeFor } from '@/features/banking/format'

export { formatDate, formatMoney, formatMonth, localeFor }

/**
 * Importe escrito a mano con coma o punto (`12,50`, `12.50`). Devuelve `null`
 * si no es un número. El redondeo y el límite de decimales los valida la API.
 */
export function parseAmount(text: string): number | null {
  const normalized = text.trim().replace(',', '.')
  if (!/^-?\d+(\.\d+)?$/.test(normalized)) {
    return null
  }

  const value = Number(normalized)
  return Number.isFinite(value) ? value : null
}

/** Importe sin el símbolo, para rellenar un campo de edición. */
export function amountInputValue(value: number): string {
  return Math.abs(value).toFixed(2)
}

/** `2026-10-01` o `2026-10-05` como clave de mes `2026-10`. */
export function monthKey(value: string): string {
  return value.slice(0, 7)
}

/** Mes de un periodo o de un concepto (`2026-10`) en el idioma activo. */
export function formatPeriod(value: string, language: string): string {
  return formatMonth(value, language)
}

/** Clase del tema para un importe: negativo, positivo o ninguno. */
export function amountClass(value: number): string {
  if (value < 0) {
    return 'text-destructive'
  }

  if (value > 0) {
    return 'text-primary'
  }

  return ''
}

/** Fecha de hoy (`yyyy-MM-dd`) en la zona del navegador. */
export function todayISO(): string {
  const now = new Date()
  const month = String(now.getMonth() + 1).padStart(2, '0')
  const day = String(now.getDate()).padStart(2, '0')
  return `${now.getFullYear()}-${month}-${day}`
}
