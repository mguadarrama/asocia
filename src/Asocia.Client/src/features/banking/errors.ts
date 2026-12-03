import { useTranslation } from 'react-i18next'

import { translateApiError } from '@/api/errors'

import { BankingApiError } from './api'

/** Traduce un error de la API de banco al idioma activo. */
export function useBankingErrorMessage() {
  const { t } = useTranslation('banking')

  return (error: unknown): string => {
    if (error instanceof BankingApiError) {
      return translateApiError(t, error.problem)
    }

    return t('errors.network', { ns: 'common' })
  }
}

/** Errores por campo de un validation.failed, en camelCase. */
export function fieldErrors(error: unknown): Record<string, string[]> {
  if (error instanceof BankingApiError && error.problem?.code === 'validation.failed') {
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
