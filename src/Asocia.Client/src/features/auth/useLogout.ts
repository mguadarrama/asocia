import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from 'react-router'

import { api } from '@/api/client'
import { resetIdentity } from '@/api/session'

export function useLogout() {
  const queryClient = useQueryClient()
  const navigate = useNavigate()

  return useMutation({
    mutationFn: async () => {
      const { response } = await api.POST('/api/v1/auth/logout')
      if (!response.ok && response.status !== 401) {
        throw new Error(`logout_failed_${response.status}`)
      }
    },
    // Solo se da la sesión por cerrada si el servidor lo confirma (o ya no
    // había sesión). Si falla, la cookie sigue viva: se muestra el error y se
    // puede reintentar sin salir de la página.
    onSuccess: async () => {
      await resetIdentity(queryClient, null)
      navigate('/login', { replace: true })
    },
  })
}
