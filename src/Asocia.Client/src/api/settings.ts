import { useQuery } from '@tanstack/react-query'

import { api } from './client'
import type { components } from './schema'

export type PublicSettings = components['schemas']['PublicSettingsResponse']
export type LanguageCode = PublicSettings['defaultCulture']

export const publicSettingsQueryKey = ['settings', 'public'] as const

export async function fetchPublicSettings(): Promise<PublicSettings> {
  const { data, response } = await api.GET('/api/v1/settings/public')

  if (!response.ok || !data) {
    throw new Error(`settings_unavailable_${response.status}`)
  }

  return data
}

/** Lectura tolerante a fallos: se usa al arrancar para elegir el idioma. */
export async function loadPublicSettings(): Promise<PublicSettings | null> {
  try {
    return await fetchPublicSettings()
  } catch {
    return null
  }
}

export function usePublicSettings() {
  return useQuery<PublicSettings>({
    queryKey: publicSettingsQueryKey,
    queryFn: fetchPublicSettings,
    staleTime: 10 * 60_000,
    retry: 1,
  })
}
