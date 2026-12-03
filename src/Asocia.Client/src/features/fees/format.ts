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

/** Fecha con el formato del idioma activo (`31 ene 2026` / `31 de gen. 2026`). */
export function formatDate(value: string, language: string): string {
  return new Intl.DateTimeFormat(localeFor(language), { dateStyle: 'medium' }).format(
    parseDateOnly(value),
  )
}

/**
 * Periodo de una cuota: el mes y el año si empieza y acaba el mismo mes
 * («enero de 2026»), el rango si dura más y vacío si la cuota no tiene periodo
 * (de ingreso o extraordinaria).
 */
export function formatPeriod(
  start: string | null,
  end: string | null,
  language: string,
): string {
  if (!start) {
    return ''
  }

  const locale = localeFor(language)
  const from = parseDateOnly(start)

  if (!end) {
    return new Intl.DateTimeFormat(locale, { month: 'long', year: 'numeric' }).format(from)
  }

  const to = parseDateOnly(end)
  if (from.getFullYear() === to.getFullYear() && from.getMonth() === to.getMonth()) {
    return new Intl.DateTimeFormat(locale, { month: 'long', year: 'numeric' }).format(from)
  }

  const short = new Intl.DateTimeFormat(locale, { dateStyle: 'short' })
  return `${short.format(from)} – ${short.format(to)}`
}
