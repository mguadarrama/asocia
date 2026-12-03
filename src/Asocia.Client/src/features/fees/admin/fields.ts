/** Códigos de validación por campo, uno por campo, para pintarlos bajo el input. */
export type FieldErrors = Record<string, string>

/** Del mapa de `validation.failed` (`{ name: ['required'] }`) al primer código. */
export function firstFieldCodes(fields: Record<string, string[]>): FieldErrors {
  return Object.fromEntries(
    Object.entries(fields).map(([field, codes]) => [field, codes[0] ?? 'required']),
  )
}
