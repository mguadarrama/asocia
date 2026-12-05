import type { LucideIcon } from 'lucide-react'
import {
  BookOpenIcon,
  HomeIcon,
  LandmarkIcon,
  MoreHorizontalIcon,
  ReceiptIcon,
  SettingsIcon,
  UserIcon,
  UsersIcon,
  WalletIcon,
} from 'lucide-react'

import type { Role } from '@/api/me'
import { hasPermission, type Permission } from '@/app/permissions'

/**
 * Estructura de la navegación lateral. Cada módulo añade sus entradas aquí:
 * la ruta, la clave de traducción (namespace:clave), el icono y la política
 * que la deja ver. Las políticas están en `app/permissions.ts` y son las
 * mismas que las de la API.
 */
export type NavigationSubItem = {
  to: string
  labelKey: string
  permission?: Permission
  /** La ruta es exacta: no marca también sus rutas hijas. */
  end?: boolean
}

export type NavigationItem = {
  to: string
  labelKey: string
  icon: LucideIcon
  requiresAuth: boolean
  permission?: Permission
  group: NavigationGroupKey
  end?: boolean
  /** Subpáginas que se despliegan bajo la sección. */
  subItems?: NavigationSubItem[]
}

export type NavigationGroupKey = 'home' | 'myArea' | 'members' | 'treasury' | 'settings'

export type NavigationGroup = {
  key: NavigationGroupKey
  /** Sin título, el grupo va arriba (Inicio). */
  labelKey?: string
  items: NavigationItem[]
}

export const navigationGroups: NavigationGroup[] = [
  {
    key: 'home',
    items: [
      {
        to: '/',
        labelKey: 'Nav_Home',
        icon: HomeIcon,
        requiresAuth: true,
        group: 'home',
        end: true,
      },
    ],
  },
  {
    key: 'myArea',
    labelKey: 'common:Nav_Group_MyArea',
    items: [
      {
        to: '/my-fees',
        labelKey: 'fees:Nav_MyFees',
        icon: WalletIcon,
        requiresAuth: true,
        group: 'myArea',
      },
      {
        to: '/my-data',
        labelKey: 'Nav_MyData',
        icon: UserIcon,
        requiresAuth: true,
        group: 'myArea',
      },
    ],
  },
  {
    key: 'members',
    labelKey: 'members:Nav_Members',
    items: [
      {
        to: '/members',
        labelKey: 'members:Nav_Register',
        icon: UsersIcon,
        requiresAuth: true,
        permission: 'board',
        group: 'members',
      },
    ],
  },
  {
    key: 'treasury',
    labelKey: 'common:Nav_Group_Treasury',
    items: [
      {
        to: '/fees',
        labelKey: 'fees:Nav_Fees',
        icon: ReceiptIcon,
        requiresAuth: true,
        permission: 'treasuryRead',
        group: 'treasury',
        subItems: [
          {
            to: '/fees/charges',
            labelKey: 'common:Nav_Sub_FeeCharges',
          },
          {
            to: '/fees/types',
            labelKey: 'fees:Types_Title',
          },
        ],
      },
      {
        to: '/banking',
        labelKey: 'banking:Nav_Banking',
        icon: LandmarkIcon,
        requiresAuth: true,
        permission: 'treasuryRead',
        group: 'treasury',
        subItems: [
          {
            to: '/banking/import',
            labelKey: 'banking:Link_Import',
            permission: 'treasury',
          },
          {
            to: '/banking/imports',
            labelKey: 'banking:Link_Imports',
          },
          {
            to: '/banking/reconcile',
            labelKey: 'banking:Reconcile_Title',
            permission: 'treasuryRead',
          },
          {
            to: '/banking/accounts',
            labelKey: 'banking:Link_Accounts',
          },
        ],
      },
      {
        to: '/ledger',
        labelKey: 'ledger:Nav_Cash',
        icon: BookOpenIcon,
        requiresAuth: true,
        permission: 'treasuryRead',
        group: 'treasury',
        subItems: [
          {
            to: '/ledger/movements',
            labelKey: 'ledger:Link_Movements',
          },
          {
            to: '/ledger/classify',
            labelKey: 'ledger:Link_Classify',
          },
          {
            to: '/ledger/cash',
            labelKey: 'ledger:Nav_Cash',
          },
          {
            to: '/ledger/documents',
            labelKey: 'ledger:Link_Documents',
          },
          {
            to: '/ledger/rules',
            labelKey: 'ledger:Link_Rules',
          },
          {
            to: '/ledger/categories',
            labelKey: 'ledger:Link_Categories',
          },
          {
            to: '/ledger/accounts',
            labelKey: 'common:Nav_Sub_LedgerAccounts',
          },
          {
            to: '/ledger/statement',
            labelKey: 'ledger:Link_Statement',
          },
          {
            to: '/ledger/export',
            labelKey: 'ledger:Link_Export',
          },
        ],
      },
    ],
  },
  {
    key: 'settings',
    labelKey: 'common:Nav_Group_Settings',
    items: [
      {
        to: '/settings',
        labelKey: 'settings:Nav_Settings',
        icon: SettingsIcon,
        requiresAuth: true,
        permission: 'settingsRead',
        group: 'settings',
        subItems: [
          {
            to: '/settings',
            labelKey: 'common:Nav_Section_Association',
            end: true,
          },
          {
            to: '/settings/home',
            labelKey: 'settings:Nav_PublicHome',
          },
          {
            to: '/settings/roles',
            labelKey: 'settings:Nav_Roles',
          },
          {
            to: '/settings/privacy',
            labelKey: 'settings:Nav_Privacy',
          },
          {
            to: '/settings/audit',
            labelKey: 'settings:Nav_Audit',
          },
          {
            to: '/settings/email',
            labelKey: 'email:Menu_Emails',
            permission: 'admin',
          },
        ],
      },
    ],
  },
]

/** Deja solo las entradas que la sesión puede ver. */
export function visibleNavigationItems(
  items: NavigationItem[],
  isAuthenticated: boolean,
  roles: readonly Role[],
): NavigationItem[] {
  return items
    .filter((item) => isVisible(item, isAuthenticated, roles))
    .map((item) => ({
      ...item,
      subItems: item.subItems?.filter((subItem) => isVisible(subItem, isAuthenticated, roles)),
    }))
}

export function visibleSubItems(
  item: NavigationItem,
  isAuthenticated: boolean,
  roles: readonly Role[],
): NavigationSubItem[] {
  return (item.subItems ?? []).filter((subItem) => isVisible(subItem, isAuthenticated, roles))
}

/** Grupos con sus entradas ya filtradas. Un grupo vacío no se pinta. */
export function visibleNavigationGroups(
  isAuthenticated: boolean,
  roles: readonly Role[],
): NavigationGroup[] {
  return navigationGroups
    .map((group) => ({
      ...group,
      items: visibleNavigationItems(group.items, isAuthenticated, roles),
    }))
    .filter((group) => group.items.length > 0)
}

function isVisible(
  entry: { requiresAuth?: boolean; permission?: Permission },
  isAuthenticated: boolean,
  roles: readonly Role[],
): boolean {
  if (entry.requiresAuth && !isAuthenticated) {
    return false
  }

  if (entry.permission && !hasPermission(roles, entry.permission)) {
    return false
  }

  return true
}

export function itemIsActive(item: NavigationItem, pathname: string): boolean {
  if (item.end) {
    return pathname === item.to
  }

  return pathname === item.to || pathname.startsWith(`${item.to}/`)
}

export function subItemIsActive(subItem: NavigationSubItem, pathname: string): boolean {
  if (subItem.end) {
    return pathname === subItem.to
  }

  return pathname === subItem.to || pathname.startsWith(`${subItem.to}/`)
}

export type NavigationLocation = {
  group: NavigationGroup
  item: NavigationItem
  subItem?: NavigationSubItem
}

/**
 * Dónde está la ruta actual dentro del menú. Sirve para las migas de pan y
 * para el título de la cabecera del móvil.
 */
export function findNavigationLocation(pathname: string): NavigationLocation | null {
  for (const group of navigationGroups) {
    for (const item of group.items) {
      if (!itemIsActive(item, pathname)) {
        continue
      }

      const subItem = [...(item.subItems ?? [])]
        .sort((left, right) => right.to.length - left.to.length)
        .find((candidate) => subItemIsActive(candidate, pathname))

      return { group, item, subItem }
    }
  }

  return null
}

/** Claves de traducción de las migas: grupo › sección › subpágina. */
export function navigationBreadcrumbKeys(pathname: string): string[] {
  const location = findNavigationLocation(pathname)
  if (!location) {
    return []
  }

  return [location.group.labelKey, location.item.labelKey, location.subItem?.labelKey].filter(
    (key, index, keys): key is string => Boolean(key) && keys.indexOf(key) === index,
  )
}

/** Accesos de la barra inferior del móvil, según la primera regla que encaje. */
export type MobileNavigationEntry =
  | { kind: 'link'; to: string; labelKey: string; icon: LucideIcon }
  | { kind: 'more'; labelKey: string; icon: LucideIcon }

function mobileEntry(to: string, labelKey?: string): MobileNavigationEntry {
  const item = navigationGroups.flatMap((group) => group.items).find((entry) => entry.to === to)

  if (!item) {
    throw new Error(`No existe la entrada de navegación ${to}`)
  }

  return { kind: 'link', to: item.to, labelKey: labelKey ?? item.labelKey, icon: item.icon }
}

export function mobileNavigation(roles: readonly Role[]): MobileNavigationEntry[] {
  const more: MobileNavigationEntry = {
    kind: 'more',
    labelKey: 'Nav_More',
    icon: MoreHorizontalIcon,
  }

  if (hasPermission(roles, 'admin')) {
    return [
      mobileEntry('/'),
      mobileEntry('/members', 'members:Nav_Members'),
      mobileEntry('/settings'),
      more,
    ]
  }

  if (hasPermission(roles, 'treasury')) {
    return [
      mobileEntry('/'),
      mobileEntry('/fees'),
      mobileEntry('/banking'),
      mobileEntry('/ledger'),
      more,
    ]
  }

  if (hasPermission(roles, 'board')) {
    return [
      mobileEntry('/'),
      mobileEntry('/members', 'members:Nav_Members'),
      mobileEntry('/fees'),
      more,
    ]
  }

  return [mobileEntry('/'), mobileEntry('/my-fees'), mobileEntry('/my-data')]
}

const ROLE_ORDER: Role[] = ['Admin', 'President', 'Secretary', 'Treasurer']

const ROLE_LABEL_KEYS: Record<Role, string> = {
  Admin: 'settings:Roles_Role_Admin',
  President: 'settings:Roles_Role_President',
  Secretary: 'settings:Roles_Role_Secretary',
  Treasurer: 'settings:Roles_Role_Treasurer',
}

/** El cargo que se enseña junto al nombre: el de más responsabilidad. */
export function roleLabelKey(roles: readonly Role[]): string {
  const role = ROLE_ORDER.find((candidate) => roles.includes(candidate))
  return role ? ROLE_LABEL_KEYS[role] : 'Nav_Role_Member'
}

/** Iniciales para el avatar: como mucho dos letras. */
export function initialsOf(displayName: string | null | undefined): string {
  const words = (displayName ?? '').trim().split(/\s+/).filter(Boolean).slice(0, 2)
  const initials = words.map((word) => word[0]).join('')
  return initials ? initials.toUpperCase() : '?'
}
