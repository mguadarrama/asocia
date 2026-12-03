import type { Role } from '@/api/me'
import { hasPermission, type Permission } from '@/app/permissions'

/**
 * Entradas del menú. Cada módulo añade las suyas aquí: la ruta, la clave de
 * traducción (namespace:clave) y la política que la deja ver. Las políticas
 * están en `app/permissions.ts` y son las mismas que las de la API.
 */
export type NavigationItem = {
  to: string
  labelKey: string
  requiresAuth: boolean
  permission?: Permission
  /** Agrupa la entrada bajo un título del menú. Sin grupo, va arriba. */
  group?: NavigationGroupKey
  end?: boolean
}

export type NavigationGroupKey = 'members' | 'treasury' | 'settings'

export type NavigationGroup = {
  key: NavigationGroupKey
  labelKey: string
  items: NavigationItem[]
}

/** Arriba del menú, para cualquier socio con sesión. */
export const primaryNavigationItems: NavigationItem[] = [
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
    to: '/my-data',
    labelKey: 'Nav_MyData',
    requiresAuth: true,
  },
]

/** Debajo, agrupadas por ámbito y según el rol. */
export const navigationItems: NavigationItem[] = [
  {
    to: '/members',
    labelKey: 'members:Nav_Members',
    requiresAuth: true,
    permission: 'board',
    group: 'members',
  },
  {
    to: '/fees',
    labelKey: 'fees:Nav_Fees',
    requiresAuth: true,
    permission: 'treasuryRead',
    group: 'treasury',
  },
  {
    to: '/banking',
    labelKey: 'banking:Nav_Banking',
    requiresAuth: true,
    permission: 'treasuryRead',
    group: 'treasury',
  },
  {
    to: '/ledger',
    labelKey: 'ledger:Nav_Ledger',
    requiresAuth: true,
    permission: 'treasuryRead',
    group: 'treasury',
  },
  {
    to: '/settings',
    labelKey: 'settings:Nav_Settings',
    requiresAuth: true,
    permission: 'settingsRead',
    group: 'settings',
  },
]

export const navigationGroupLabels: Record<NavigationGroupKey, string> = {
  members: 'members:Nav_Members',
  treasury: 'common:Nav_Group_Treasury',
  settings: 'common:Nav_Group_Settings',
}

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

    if (item.permission && !hasPermission(roles, item.permission)) {
      return false
    }

    return true
  })
}

/**
 * Agrupa las entradas visibles en el orden de `navigationGroupLabels`.
 * Un grupo que se queda con una sola entrada se pinta como ese enlace.
 */
export function visibleNavigationGroups(
  isAuthenticated: boolean,
  roles: Role[],
): NavigationGroup[] {
  const visible = visibleNavigationItems(navigationItems, isAuthenticated, roles)
  const keys = Object.keys(navigationGroupLabels) as NavigationGroupKey[]

  return keys
    .map((key) => ({
      key,
      labelKey: navigationGroupLabels[key],
      items: visible.filter((item) => item.group === key),
    }))
    .filter((group) => group.items.length > 0)
}
