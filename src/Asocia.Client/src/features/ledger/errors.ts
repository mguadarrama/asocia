import { useTranslation } from 'react-i18next'

import { readProblem, translateApiError, translateFieldError, type ProblemDetails } from '@/api/errors'

// Error de la API de contabilidad con el ProblemDetails completo: las
// pantallas necesitan el código (para traducirlo) y los errores por campo.
export class LedgerApiError extends Error {
  readonly problem: ProblemDetails | null

  readonly status: number

  constructor(problem: ProblemDetails | null, status: number) {
    super(problem?.code ?? `ledger_${status}`)
    this.name = 'LedgerApiError'
    this.problem = problem
    this.status = status
  }
}

function isProblem(value: unknown): value is ProblemDetails {
  return (
    Boolean(value) &&
    typeof value === 'object' &&
    typeof (value as ProblemDetails).code === 'string'
  )
}

export async function problemFrom(response: Response, error: unknown): Promise<ProblemDetails | null> {
  if (isProblem(error)) {
    return error
  }

  return readProblem(response)
}

/** Traduce un error de la API de contabilidad al idioma activo. */
export function useLedgerErrorMessage() {
  const { t } = useTranslation('ledger')

  return (error: unknown): string => {
    if (error instanceof LedgerApiError) {
      return translateApiError(t, error.problem)
    }

    return t('errors.network', { ns: 'common' })
  }
}

/** Errores por campo de un validation.failed, en camelCase. */
export function fieldErrors(error: unknown): Record<string, string[]> {
  if (error instanceof LedgerApiError && error.problem?.code === 'validation.failed') {
    return error.problem.errors ?? {}
  }

  return {}
}

/** Traduce el primer código de error de un campo, si lo hay. */
export function useFieldError() {
  const { t } = useTranslation(['ledger', 'common'])

  return (errors: Record<string, string[]>, field: string): string | undefined => {
    const code = errors[field]?.[0]
    return code ? translateFieldError(t, code) : undefined
  }
}
