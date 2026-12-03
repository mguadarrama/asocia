import type { ReactNode } from 'react'
import { Navigate, useLocation } from 'react-router'

import { useMe } from '@/api/me'
import { LoadingScreen } from '@/app/LoadingScreen'

/** Sin sesión se va al login y se guarda la ruta de vuelta. */
export function RequireAuth({ children }: { children: ReactNode }) {
  const me = useMe()
  const location = useLocation()

  if (me.isPending) {
    return <LoadingScreen />
  }

  if (!me.data) {
    // Solo el pathname: la query puede llevar filtros con datos personales.
    const returnTo = location.pathname
    return <Navigate to={`/login?returnTo=${encodeURIComponent(returnTo)}`} replace />
  }

  return <>{children}</>
}
