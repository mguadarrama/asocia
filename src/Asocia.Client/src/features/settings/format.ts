// Formato de fechas de Ajustes: las mismas reglas que DateText de Razor
// (dd/mm/aaaa y, en los instantes, la hora local del navegador).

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
