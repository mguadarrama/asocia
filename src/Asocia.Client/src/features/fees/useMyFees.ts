import { useQuery } from '@tanstack/react-query'

import { api } from '@/api/client'
import type { components } from '@/api/schema'

export type MyFees = components['schemas']['MyFeesResponse']
export type FeeCharge = components['schemas']['FeeChargeResponse']

export const myFeesQueryKey = ['fees', 'my'] as const

/** Error de la API con el código estable (`fees.not_found`, `internal.error`…). */
export class ApiProblemError extends Error {
  readonly code: string

  constructor(code: string) {
    super(code)
    this.name = 'ApiProblemError'
    this.code = code
  }
}

export async function fetchMyFees(): Promise<MyFees> {
  const { data, error, response } = await api.GET('/api/v1/me/fees')

  if (!response.ok || !data) {
    throw new ApiProblemError(error?.code ?? `fees_${response.status}`)
  }

  return data
}

/** Las cuotas del socio con sesión. La clave es la misma en Inicio y en Mis cuotas. */
export function useMyFees() {
  return useQuery({
    queryKey: myFeesQueryKey,
    queryFn: fetchMyFees,
  })
}

/** Código del error para traducirlo, o `network` si la petición no llegó. */
export function errorCode(error: unknown): string {
  return error instanceof ApiProblemError ? error.code : 'network'
}
