import { useMe, type Role } from '@/api/me'

/**
 * Políticas de permiso de `docs/roles.md`, con los mismos roles que las
 * políticas de la API (`Policies.cs`). El servidor manda: estas comprobaciones
 * solo deciden qué se pinta en React.
 */
export type Permission =
  | 'treasury'
  | 'treasuryRead'
  | 'secretary'
  | 'board'
  | 'settingsRead'
  | 'admin'

export const PERMISSION_ROLES: Record<Permission, readonly Role[]> = {
  treasury: ['Treasurer', 'Admin'],
  treasuryRead: ['Treasurer', 'Secretary', 'President', 'Admin'],
  secretary: ['Secretary', 'Admin'],
  board: ['Treasurer', 'Secretary', 'President', 'Admin'],
  settingsRead: ['President', 'Admin'],
  admin: ['Admin'],
}

/** ¿Los roles de la sesión incluyen la política? */
export function hasPermission(roles: readonly Role[], permission: Permission): boolean {
  return PERMISSION_ROLES[permission].some((role) => roles.includes(role))
}

/**
 * Devuelve una función que dice si la sesión tiene cada política:
 *
 * ```ts
 * const can = useCan()
 * const mayOperate = can('treasury')
 * ```
 *
 * Sin sesión (o mientras carga `me`) no se tiene ningún permiso.
 */
export function useCan(): (permission: Permission) => boolean {
  const { data: me } = useMe()
  const roles = me?.roles ?? []

  return (permission) => hasPermission(roles, permission)
}
