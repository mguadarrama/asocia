import type { QueryClient } from '@tanstack/react-query'

import { meQueryKey, type Me } from './me'

/**
 * Cambio de identidad en la misma pestaña (verify, cierre de sesión o un 401).
 * Cancela lo que esté en vuelo y vacía la caché para que ninguna consulta
 * privada enseñe datos de la sesión anterior; después deja `me` con la
 * identidad que el servidor acaba de confirmar (`null` si ya no hay sesión).
 *
 * La identidad se pasa en vez de volver a pedirla: el verify ya la devuelve y
 * tras un logout o un 401 se sabe que no hay ninguna. Un `GET /me` extra solo
 * añadiría una petición y, en el caso del 401, podría realimentar el bucle.
 */
export async function resetIdentity(
  queryClient: QueryClient,
  identity: Me | null,
): Promise<void> {
  await queryClient.cancelQueries()
  queryClient.clear()
  queryClient.setQueryData(meQueryKey, identity)
}
