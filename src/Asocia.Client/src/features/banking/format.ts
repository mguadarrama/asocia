import type { Language } from '@/i18n'

const LOCALES: Record<Language, string> = {
  es: 'es-ES',
  ca: 'ca-ES',
}

/** Locale de Intl para el idioma activo: es-ES o ca-ES. */
export function localeFor(language: string): string {
  return LOCALES[language as Language] ?? LOCALES.es
}

/** Importe en euros con el formato y el idioma activos. */
export function formatMoney(value: number, language: string): string {
  return new Intl.NumberFormat(localeFor(language), {
    style: 'currency',
    currency: 'EUR',
  }).format(value)
}

/** `YYYY-MM-DD` como fecha local: no se desplaza un día por la zona horaria. */
function parseDateOnly(value: string): Date {
  const [year, month, day] = value.split('-').map(Number)
  return new Date(year, month - 1, day)
}

/** Fecha con el formato del idioma activo (`1 feb 2026` / `1 de febr. 2026`). */
export function formatDate(value: string, language: string): string {
  return new Intl.DateTimeFormat(localeFor(language), { dateStyle: 'medium' }).format(
    parseDateOnly(value),
  )
}

/** Instante UTC (ISO) con fecha y hora en la zona del navegador. */
export function formatDateTime(value: string, language: string): string {
  return new Intl.DateTimeFormat(localeFor(language), {
    dateStyle: 'medium',
    timeStyle: 'short',
  }).format(new Date(value))
}

/**
 * Mes de un periodo (`2026-10-01`) o de un concepto de cuota (`2026-10`):
 * «octubre de 2026» / «octubre de 2026». Si no es un mes, se deja tal cual.
 */
export function formatMonth(value: string, language: string): string {
  const month = /^\d{4}-\d{2}/.exec(value)
  if (!month) {
    return value
  }

  return new Intl.DateTimeFormat(localeFor(language), {
    month: 'long',
    year: 'numeric',
  }).format(parseDateOnly(`${month[0]}-01`))
}

/** Concepto de un pago: un mes (`2026-10`) o el nombre de la cuota. */
export function formatConcept(concept: string, language: string): string {
  return /^\d{4}-\d{2}$/.test(concept) ? formatMonth(concept, language) : concept
}

/** Lista de meses en el idioma activo: «marzo y abril de 2026». */
export function joinMonths(values: string[], language: string): string {
  const months = values.map((value) => formatMonth(value, language))
  if (months.length <= 1) {
    return months[0] ?? ''
  }

  const conjunction = language === 'ca' ? ' i ' : ' y '
  return `${months.slice(0, -1).join(', ')}${conjunction}${months[months.length - 1]}`
}

/** Porcentaje de la puntuación de una sugerencia (`0.95` → «95 %»). */
export function formatScore(score: number, language: string): string {
  return new Intl.NumberFormat(localeFor(language), {
    style: 'percent',
    maximumFractionDigits: 0,
  }).format(score)
}
