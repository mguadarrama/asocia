import { useQuery } from '@tanstack/react-query'

import { api } from '@/api/client'
import { useMe } from '@/api/me'
import type { components } from '@/api/schema'
import { ApiProblemError } from '@/features/fees/useMyFees'

export type MyProfile = components['schemas']['MeProfileResponse']
export type MyDataMember = components['schemas']['MyDataMemberResponse']

/** La clave lleva el socio: dos identidades nunca comparten los datos. */
export const myProfileQueryKey = (memberId: number | undefined) =>
  ['me', 'profile', memberId ?? null] as const

export async function fetchMyProfile(): Promise<MyProfile> {
  const { data, error, response } = await api.GET('/api/v1/me/profile')

  if (!response.ok || !data) {
    throw new ApiProblemError(error?.code ?? `profile_${response.status}`)
  }

  return data
}

/** La ficha propia de la persona con sesión. */
export function useMyProfile() {
  const me = useMe()
  const memberId = me.data?.memberId

  return useQuery({
    queryKey: myProfileQueryKey(memberId),
    queryFn: fetchMyProfile,
    enabled: memberId !== undefined,
  })
}
