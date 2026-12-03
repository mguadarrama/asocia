import type { ReactNode } from 'react'
import { Navigate, useLocation } from 'react-router'

import type { Role } from '@/api/me'
import { useMe } from '@/api/me'
import { LoadingScreen } from '@/app/LoadingScreen'

type RequireRoleProps = {
  roles: Role[]
  children: ReactNode
}

/** Exige sesión y al menos uno de los roles indicados. */
export function RequireRole({ roles, children }: RequireRoleProps) {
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

  const allowed = roles.some((role) => me.data?.roles.includes(role))
  if (!allowed) {
    return <Navigate to="/forbidden" replace />
  }

  return <>{children}</>
}
