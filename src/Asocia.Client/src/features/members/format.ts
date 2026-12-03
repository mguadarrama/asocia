// Formato único de las pantallas de socios: las mismas reglas que DateText y
// MoneyText de la parte Razor, sin depender de la cultura del navegador.

const ISO_DATE = /^\d{4}-\d{2}-\d{2}/

function pad(value: number): string {
  return String(value).padStart(2, '0')
}

/** Una fecha `date` de la API ("2026-01-15") como dd/mm/aaaa. */
export function formatDate(value: string): string {
  if (!ISO_DATE.test(value)) {
    return value
  }

  const [year, month, day] = value.slice(0, 10).split('-')
  return `${day}/${month}/${year}`
}

/** Un instante UTC de la API como dd/mm/aaaa hh:mm en la hora local. */
export function formatDateTime(value: string): string {
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) {
    return value
  }

  return `${pad(date.getDate())}/${pad(date.getMonth() + 1)}/${date.getFullYear()} ${pad(
    date.getHours(),
  )}:${pad(date.getMinutes())}`
}

/** Importe en euros con dos decimales y el idioma activo. */
export function formatAmount(amount: number, language: string): string {
  return new Intl.NumberFormat(language, {
    style: 'currency',
    currency: 'EUR',
  }).format(amount)
}

/** El historial guarda fechas ISO dentro de Details: se muestran como el resto. */
export function formatHistoryDetails(details: string | null | undefined): string {
  if (!details) {
    return ''
  }

  return details.replace(/\b\d{4}-\d{2}-\d{2}\b/g, (match) => formatDate(match))
}

/**
 * Lee el importe propio de la cuota como en MoneyText: acepta "12,50" y
 * "12.50". Devuelve undefined si el texto no es un número.
 */
export function parseAmountInput(text: string): number | null | undefined {
  const raw = text.trim()
  if (raw.length === 0) {
    return null
  }

  let normalized = raw.replace(/[€\s]/g, '')
  if (normalized.includes(',')) {
    normalized = normalized.replace(/\./g, '').replace(',', '.')
  }

  const value = Number(normalized)
  return Number.isFinite(value) ? value : undefined
}

/** Un importe de la API para el campo de texto: 12.5 → "12,50". */
export function formatAmountInput(amount: number): string {
  return amount.toFixed(2).replace('.', ',')
}
