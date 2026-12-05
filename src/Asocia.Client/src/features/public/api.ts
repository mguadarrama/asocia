import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'

import { api } from '@/api/client'
import type { components } from '@/api/schema'

export type PublicHome = components['schemas']['PublicHomeResponse']

/**
 * Contenido de la portada pública. La cultura va en la query para que el
 * servidor devuelva el texto en el idioma de la interfaz (con el otro como
 * respaldo) sin depender de la cookie de idioma.
 */
export function usePublicHome() {
  const { i18n } = useTranslation()

  return useQuery<PublicHome>({
    queryKey: ['public', 'home', i18n.language],
    queryFn: async () => {
      const { data, response } = await api.GET('/api/v1/public/home', {
        params: { query: { culture: i18n.language } },
      })

      if (!response.ok || !data) {
        throw new Error(`public_home_${response.status}`)
      }

      return data
    },
    staleTime: 10 * 60_000,
    retry: 1,
  })
}
