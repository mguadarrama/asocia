import { useEffect, useRef } from 'react'
import { useQueryClient } from '@tanstack/react-query'

import { api } from '@/api/client'
import { useMe } from '@/api/me'
import { TREASURY_ROLES } from '@/features/banking/types'
import { feesKeys } from '@/features/fees/admin/api'

/**
 * Pide a la API que cree las cuotas mensuales que falten al abrir una pantalla
 * de tesorería. Los GET ya no escriben (tarea 207): el trabajo diario del
 * servidor las genera igualmente, esto solo evita esperar a mañana.
 *
 * Se lanza una sola vez por montaje —también con StrictMode o si la pantalla
 * se vuelve a pintar— y solo con un rol de Tesorería, la misma política que
 * `Policies.Treasury`. Un fallo se ignora: la pantalla se pinta con lo que
 * haya.
 */
export function useEnsureDueCharges() {
  const me = useMe()
  const queryClient = useQueryClient()
  const started = useRef(false)

  const canRun =
    me.data?.roles.some((role) => TREASURY_ROLES.includes(role)) ?? false

  useEffect(() => {
    if (!canRun || started.current) {
      return
    }

    // Se marca antes de la petición: StrictMode ejecuta el efecto dos veces y
    // la segunda no puede volver a pedirlo.
    started.current = true

    void (async () => {
      try {
        const { data, response } = await api.POST('/api/v1/fee-charges/ensure-due')
        if (!response.ok || !data || data.created <= 0) {
          return
        }

        // Han aparecido cuotas: se repintan «Quién debe qué», «Mis cuotas» y
        // Revisar ingresos. La clave de conciliación es la de `banking/api`.
        await Promise.all([
          queryClient.invalidateQueries({ queryKey: feesKeys.root }),
          queryClient.invalidateQueries({ queryKey: ['banking', 'reconcile'] }),
        ])
      } catch {
        // Sin conexión o error del servidor: la lista se pinta igual.
      }
    })()
  }, [canRun, queryClient])
}
