import type { Role } from '@/api/me'
import { BOARD_ROLES } from '@/features/members/roles'

/**
 * Entradas del menú. Cada módulo añade las suyas aquí: la ruta, la clave de
 * traducción (namespace:clave) y quién puede verla.
 */
export type NavigationItem = {
  to: string
  labelKey: string
  requiresAuth: boolean
  roles?: Role[]
  end?: boolean
}

export const navigationItems: NavigationItem[] = [
  {
    to: '/',
    labelKey: 'Nav_Home',
    requiresAuth: true,
    end: true,
  },
  {
    to: '/my-fees',
    labelKey: 'fees:Nav_MyFees',
    requiresAuth: true,
  },
  {
    to: '/members',
    labelKey: 'members:Nav_Members',
    requiresAuth: true,
    roles: ['Treasurer', 'Secretary', 'President', 'Admin'],
  },
  {
    to: '/fees',
    labelKey: 'fees:Nav_Fees',
    requiresAuth: true,
    roles: ['Treasurer', 'President', 'Admin'],
    end: true,
  },
  {
    to: '/fees/types',
    labelKey: 'fees:Types_Title',
    requiresAuth: true,
    roles: ['Treasurer', 'President', 'Admin'],
  },
  {
    to: '/settings',
    labelKey: 'settings:Nav_Settings',
    requiresAuth: true,
    roles: ['Admin'],
  },
  {
    to: '/banking',
    labelKey: 'banking:Nav_Banking',
    requiresAuth: true,
    roles: ['Treasurer', 'President', 'Admin'],
  },
  {
    to: '/ledger',
    labelKey: 'ledger:Nav_Ledger',
    requiresAuth: true,
    roles: BOARD_ROLES,
  },
]

/** Filtra el menú según la sesión y los permisos de quien mira. */
export function visibleNavigationItems(
  items: NavigationItem[],
  isAuthenticated: boolean,
  roles: Role[],
): NavigationItem[] {
  return items.filter((item) => {
    if (item.requiresAuth && !isAuthenticated) {
      return false
    }

    if (item.roles && item.roles.length > 0 && !item.roles.some((role) => roles.includes(role))) {
      return false
    }

    return true
  })
}
