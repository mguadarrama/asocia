import { useQuery } from '@tanstack/react-query'

import { api } from '@/api/client'
import { useMe } from '@/api/me'
import type { components } from '@/api/schema'
import { ApiProblemError } from '@/features/fees/useMyFees'

export type HomeSummary = components['schemas']['HomeSummaryResponse']

/**
 * La clave lleva el socio: el resumen incluye datos privados y dos identidades
 * no pueden compartir caché.
 */
export const homeSummaryQueryKey = (memberId: number | undefined) =>
  ['home', 'summary', memberId ?? null] as const

export async function fetchHomeSummary(): Promise<HomeSummary> {
  const { data, error, response } = await api.GET('/api/v1/home/summary')

  if (!response.ok || !data) {
    throw new ApiProblemError(error?.code ?? `home_${response.status}`)
  }

  return data
}

/** Resumen de Inicio que el servidor prepara según los roles de la sesión. */
export function useHomeSummary() {
  const me = useMe()
  const memberId = me.data?.memberId

  return useQuery({
    queryKey: homeSummaryQueryKey(memberId),
    queryFn: fetchHomeSummary,
    enabled: memberId !== undefined,
  })
}
