import type { TFunction } from 'i18next'
import { useTranslation } from 'react-i18next'

import { translateApiError } from '@/api/errors'

import { SettingsApiError } from './api'

/**
 * Traduce un error de la API de ajustes. `settings.confirmation_mismatch` es
 * el único código que necesita un dato plano: el `detail` trae el número de
 * socio o la cantidad de candidatos que había que escribir.
 */
export function translateSettingsError(
  t: TFunction,
  error: unknown,
): string {
  if (error instanceof SettingsApiError) {
    const problem = error.problem
    if (problem?.code === 'settings.confirmation_mismatch') {
      if (problem.detail) {
        return t('errors.settings.confirmation_mismatch', {
          ns: 'common',
          p0: problem.detail,
        })
      }

      return t('errors.settings.confirmation_mismatch_generic', { ns: 'common' })
    }

    return translateApiError(t, problem)
  }

  return t('errors.network', { ns: 'common' })
}

/** Hook para las pantallas: devuelve el traductor con el idioma activo. */
export function useSettingsErrorMessage() {
  const { t } = useTranslation('settings')

  return (error: unknown): string => translateSettingsError(t, error)
}

/** Errores por campo de un validation.failed, en camelCase. */
export function settingsFieldErrors(error: unknown): Record<string, string[]> {
  if (error instanceof SettingsApiError && error.problem?.code === 'validation.failed') {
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
