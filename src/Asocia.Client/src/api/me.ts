import { useQuery } from '@tanstack/react-query'

import { api } from './client'
import type { components } from './schema'

export type Me = components['schemas']['MeResponse']
export type Role = Me['roles'][number]

export const meQueryKey = ['me'] as const

export async function fetchMe(): Promise<Me | null> {
  const { data, response } = await api.GET('/api/v1/me')

  if (response.status === 401) {
    return null
  }

  if (!response.ok || !data) {
    throw new Error(`me_unavailable_${response.status}`)
  }

  return data
}

export function useMe() {
  return useQuery<Me | null>({
    queryKey: meQueryKey,
    queryFn: fetchMe,
    staleTime: 5 * 60_000,
    retry: false,
  })
}
