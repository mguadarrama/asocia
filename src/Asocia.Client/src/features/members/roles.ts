import type { Role } from '@/api/me'
import { useMe } from '@/api/me'

// Las mismas políticas de la API: Board para lista y ficha, Secretary para
// altas, bajas, invitaciones e importación, Admin para convertir y anonimizar.
export const BOARD_ROLES: Role[] = ['Treasurer', 'Secretary', 'President', 'Admin']

export const SECRETARY_ROLES: Role[] = ['Secretary', 'President', 'Admin']

export const ADMIN_ROLES: Role[] = ['Admin']

export function useHasAnyRole(roles: Role[]): boolean {
  const { data: me } = useMe()
  return roles.some((role) => me?.roles.includes(role))
}
