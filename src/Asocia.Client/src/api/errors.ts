import type { TFunction } from 'i18next'

import type { components } from './schema'

export type ProblemDetails = components['schemas']['ProblemDetails']

/** Lee un ProblemDetails de la respuesta sin fallar si el cuerpo no es JSON. */
export async function readProblem(response: Response): Promise<ProblemDetails | null> {
  const contentType = response.headers.get('content-type') ?? ''
  if (!contentType.includes('json')) {
    return null
  }

  try {
    const body = (await response.json()) as unknown
    if (body && typeof body === 'object' && typeof (body as ProblemDetails).code === 'string') {
      return body as ProblemDetails
    }
  } catch {
    // Cuerpo vacío o JSON inválido: se usa el mensaje genérico.
  }

  return null
}

/** Traduce el código estable de la API (`auth.link_invalid`…) al idioma activo. */
export function translateApiError(t: TFunction, problem: ProblemDetails | null | undefined): string {
  const code = problem?.code
  if (code) {
    const translated = t(`errors.${code}`, { ns: 'common', defaultValue: '' })
    if (translated) {
      return translated
    }
  }

  return t('errors.generic', { ns: 'common' })
}

/** Códigos de validación por campo: `errors.validation.required`, etc. */
export function translateFieldError(t: TFunction, code: string): string {
  const translated = t(`errors.validation.${code}`, { ns: 'common', defaultValue: '' })
  return translated || t('errors.validation.failed', { ns: 'common' })
}
