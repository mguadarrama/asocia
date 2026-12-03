import type { ReactNode } from 'react'
import { Navigate, useLocation } from 'react-router'

import { useMe } from '@/api/me'
import { LoadingScreen } from '@/app/LoadingScreen'
import { hasPermission, type Permission } from '@/app/permissions'

type RequireRoleProps = {
  permission: Permission
  children: ReactNode
}

/** Exige sesión y la política indicada de `app/permissions.ts`. */
export function RequireRole({ permission, children }: RequireRoleProps) {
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

  if (!hasPermission(me.data.roles, permission)) {
    return <Navigate to="/forbidden" replace />
  }

  return <>{children}</>
}
