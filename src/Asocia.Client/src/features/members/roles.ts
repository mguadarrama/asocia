import type { Role } from '@/api/me'
import { PERMISSION_ROLES } from '@/app/permissions'

/**
 * @deprecated Las políticas viven en `app/permissions.ts` (`useCan()`).
 * Se conservan estos nombres solo por compatibilidad; no añadas otros aquí.
 */
export const BOARD_ROLES: Role[] = [...PERMISSION_ROLES.board]

export const SECRETARY_ROLES: Role[] = [...PERMISSION_ROLES.secretary]

export const ADMIN_ROLES: Role[] = [...PERMISSION_ROLES.admin]
