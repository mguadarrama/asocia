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
    const returnTo = `${location.pathname}${location.search}`
    return <Navigate to={`/login?returnTo=${encodeURIComponent(returnTo)}`} replace />
  }

  const allowed = roles.some((role) => me.data?.roles.includes(role))
  if (!allowed) {
    return <Navigate to="/forbidden" replace />
  }

  return <>{children}</>
}
