import { useMutation, useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'

import { api } from '@/api/client'
import type { components } from '@/api/schema'

export type PublicHome = components['schemas']['PublicHomeResponse']
export type PublicContact = components['schemas']['PublicContactResponse']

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

/**
 * Email y teléfono de contacto, solo cuando una persona pulsa el botón.
 * Va con `fetch` y no con el cliente común porque el endpoint es anónimo y
 * no necesita el token antiforgery que el middleware añade a los POST.
 */
export function useRevealPublicContact() {
  return useMutation<PublicContact>({
    mutationFn: async () => {
      // URL absoluta: los tests y el render en Node no resuelven rutas
      // relativas al construir la Request.
      const url =
        typeof window === 'undefined'
          ? '/api/v1/public/contact/reveal'
          : new URL('/api/v1/public/contact/reveal', window.location.origin).toString()

      const response = await fetch(url, {
        method: 'POST',
        credentials: 'same-origin',
        headers: { Accept: 'application/json' },
      })

      if (!response.ok) {
        throw new Error(`public_contact_${response.status}`)
      }

      return (await response.json()) as PublicContact
    },
  })
}
