/** Parámetro de la URL como entero, o undefined si falta o no es un número. */
export function numberParam(value: string | null): number | undefined {
  if (!value) {
    return undefined
  }

  const parsed = Number(value)
  return Number.isInteger(parsed) ? parsed : undefined
}
