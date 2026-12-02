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
    const returnTo = `${location.pathname}${location.search}`
    return <Navigate to={`/login?returnTo=${encodeURIComponent(returnTo)}`} replace />
  }

  return <>{children}</>
}
