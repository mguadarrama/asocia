import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'

import { api } from '@/api/client'
import type { components } from '@/api/schema'

export type PrivacyNotice = components['schemas']['PublicPrivacyNoticeResponse']

/**
 * Aviso de privacidad publico. La cultura va en la query para que el texto
 * por defecto salga en el idioma de la interfaz (el servidor localiza con
 * RequestLocalization, igual que los emails).
 */
export function usePrivacyNotice() {
  const { i18n } = useTranslation()

  return useQuery<PrivacyNotice>({
    queryKey: ['privacy', 'notice', i18n.language],
    queryFn: async () => {
      const { data, response } = await api.GET('/api/v1/privacy-notice', {
        params: { query: { culture: i18n.language } },
      })

      if (!response.ok || !data) {
        throw new Error(`privacy_${response.status}`)
      }

      return data
    },
    staleTime: 10 * 60_000,
    retry: 1,
  })
}
