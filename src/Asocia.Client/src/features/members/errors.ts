import { useTranslation } from 'react-i18next'

import { translateApiError } from '@/api/errors'

import { MemberApiError } from './api'

/** Traduce un error de la API de socios al idioma activo. */
export function useMemberErrorMessage() {
  const { t } = useTranslation('members')

  return (error: unknown): string => {
    if (error instanceof MemberApiError) {
      return translateApiError(t, error.problem)
    }

    return t('errors.network', { ns: 'common' })
  }
}

/** Errores por campo de un validation.failed, en camelCase. */
export function fieldErrors(error: unknown): Record<string, string[]> {
  if (error instanceof MemberApiError && error.problem?.code === 'validation.failed') {
    return error.problem.errors ?? {}
  }

  return {}
}

/** Primer código de error de un campo, si lo hay. */
export function firstFieldError(
  errors: Record<string, string[]>,
  field: string,
): string | undefined {
  return errors[field]?.[0]
}

/**
 * Códigos de error que no pertenecen a ningún campo del formulario: se
 * muestran como aviso general, no debajo de un campo.
 */
export function otherFieldErrors(
  errors: Record<string, string[]>,
  knownFields: string[],
): string[] {
  return Object.entries(errors)
    .filter(([field]) => !knownFields.includes(field))
    .flatMap(([, codes]) => codes)
}
