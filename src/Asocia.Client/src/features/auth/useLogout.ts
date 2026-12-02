import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from 'react-router'

import { api } from '@/api/client'
import { meQueryKey } from '@/api/me'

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
    onSettled: () => {
      queryClient.setQueryData(meQueryKey, null)
      queryClient.removeQueries({ queryKey: meQueryKey })
      navigate('/login', { replace: true })
    },
  })
}
