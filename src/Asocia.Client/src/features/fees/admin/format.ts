import { localeFor } from '@/features/fees/format'

/**
 * Etiqueta visible de una cuota mensual. El concepto guardado es neutro
 * («2026-03») para no congelar un idioma en la base de datos: aquí se
 * convierte en «Marzo 2026» / «Març 2026», como en las páginas Razor.
 */
export function formatConcept(concept: string, language: string): string {
  const match = /^(\d{4})-(\d{2})$/.exec(concept.trim())
  if (!match) {
    return concept
  }

  const year = Number(match[1])
  const month = Number(match[2])
  if (month < 1 || month > 12) {
    return concept
  }

  const locale = localeFor(language)
  const monthName = new Intl.DateTimeFormat(locale, { month: 'long' })
    .format(new Date(year, month - 1, 1))
    .replace(/^de\s+/i, '')
  const label = `${monthName} ${year}`
  return label.charAt(0).toUpperCase() + label.slice(1)
}

/** Instante UTC (`2026-01-20T10:00:00Z`) como fecha del idioma activo. */
export function formatInstant(value: string, language: string): string {
  return new Intl.DateTimeFormat(localeFor(language), { dateStyle: 'medium' }).format(
    new Date(value),
  )
}

/**
 * Lee un importe escrito a mano. Acepta «12,50» y «12.50»; si trae coma,
 * los puntos se leen como separadores de miles («1.234,56»), igual que
 * `MoneyText.TryParse` en las páginas Razor. Devuelve null si no es un
 * importe válido.
 */
export function parseAmount(text: string): number | null {
  const cleaned = text
    .trim()
    .replace(/€/g, '')
    .replace(/\u00a0/g, ' ')
    .replace(/\s/g, '')

  if (cleaned.length === 0) {
    return null
  }

  const normalized = cleaned.includes(',')
    ? cleaned.replace(/\./g, '').replace(',', '.')
    : cleaned
  if (!/^\d+(\.\d+)?$/.test(normalized)) {
    return null
  }

  const value = Number(normalized)
  if (!Number.isFinite(value)) {
    return null
  }

  const cents = value * 100
  if (Math.abs(Math.round(cents) - cents) > 1e-9) {
    return null
  }

  return value
}

/** Importe para un campo de texto: «12,50». */
export function formatAmountInput(value: number): string {
  return value.toFixed(2).replace('.', ',')
}

/** Fecha de hoy (`yyyy-MM-dd`) en la zona del navegador, para valores por defecto. */
export function todayIso(): string {
  const now = new Date()
  const month = String(now.getMonth() + 1).padStart(2, '0')
  const day = String(now.getDate()).padStart(2, '0')
  return `${now.getFullYear()}-${month}-${day}`
}
