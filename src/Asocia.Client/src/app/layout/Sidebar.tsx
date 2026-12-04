import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, NavLink, useLocation } from 'react-router'
import {
  ChevronDownIcon,
  ChevronsLeftIcon,
  ChevronsRightIcon,
  LogOutIcon,
} from 'lucide-react'

import { useMe } from '@/api/me'
import { usePublicSettings } from '@/api/settings'
import {
  findNavigationLocation,
  initialsOf,
  itemIsActive,
  roleLabelKey,
  visibleNavigationGroups,
  visibleSubItems,
  type NavigationItem,
  type NavigationSubItem,
} from '@/app/navigation'
import { languageLabelKey } from '@/app/layout/LanguageSwitcher'
import { useLogout } from '@/features/auth/useLogout'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { LANGUAGES, setLanguage, type Language } from '@/i18n'
import { cn } from '@/lib/utils'

/** Preferencia de interfaz: no guarda nada de la sesión. */
const SIDEBAR_STORAGE_KEY = 'asocia.sidebar.collapsed'

export function readSidebarCollapsed(): boolean {
  try {
    return window.localStorage.getItem(SIDEBAR_STORAGE_KEY) === 'true'
  } catch {
    return false
  }
}

function storeSidebarCollapsed(collapsed: boolean): void {
  try {
    window.localStorage.setItem(SIDEBAR_STORAGE_KEY, String(collapsed))
  } catch {
    // Sin localStorage (modo privado, permisos): se queda solo en memoria.
  }
}

/**
 * Columna lateral de escritorio. Se pliega a solo iconos y recuerda la
 * preferencia; el panel del móvil usa `SidebarContent` siempre desplegado.
 */
export function Sidebar() {
  const [collapsed, setCollapsed] = useState(readSidebarCollapsed)

  const toggleCollapsed = () => {
    setCollapsed((current) => {
      const next = !current
      storeSidebarCollapsed(next)
      return next
    })
  }

  const expand = () => {
    if (collapsed) {
      setCollapsed(false)
      storeSidebarCollapsed(false)
    }
  }

  return (
    <aside
      data-testid="sidebar"
      className={cn(
        'sticky top-0 hidden h-svh shrink-0 flex-col border-r border-sidebar-border bg-sidebar text-sidebar-foreground md:flex',
        collapsed ? 'w-16' : 'w-60',
      )}
    >
      <SidebarContent
        collapsed={collapsed}
        onToggleCollapsed={toggleCollapsed}
        onExpand={expand}
      />
    </aside>
  )
}

type SidebarContentProps = {
  collapsed: boolean
  onToggleCollapsed?: () => void
  onExpand?: () => void
  /** Se llama al navegar: el panel del móvil se cierra. */
  onNavigate?: () => void
}

export function SidebarContent({
  collapsed,
  onToggleCollapsed,
  onExpand,
  onNavigate,
}: SidebarContentProps) {
  const { t } = useTranslation()
  const { data: me } = useMe()
  const { data: settings } = usePublicSettings()
  const location = useLocation()
  const [openSections, setOpenSections] = useState<Record<string, boolean>>({})

  const associationName = settings?.associationName ?? t('App_Name')
  const groups = visibleNavigationGroups(Boolean(me), me?.roles ?? [])
  const activeItemTo = findNavigationLocation(location.pathname)?.item.to

  const isSectionOpen = (item: NavigationItem) =>
    openSections[item.to] ?? activeItemTo === item.to

  const toggleSection = (item: NavigationItem) => {
    setOpenSections((current) => ({
      ...current,
      [item.to]: !(current[item.to] ?? activeItemTo === item.to),
    }))
  }

  const openSection = (item: NavigationItem) => {
    setOpenSections((current) => ({ ...current, [item.to]: true }))
    if (collapsed) {
      onExpand?.()
    }
  }

  return (
    <div className="flex h-full min-h-0 flex-col">
      <div
        className={cn(
          'flex h-14 shrink-0 items-center gap-2 border-b border-sidebar-border px-3',
          collapsed && 'justify-center px-0',
        )}
      >
        {collapsed ? null : (
          <Link
            to="/"
            onClick={onNavigate}
            className="flex min-w-0 flex-1 items-center gap-2 rounded-md outline-none focus-visible:ring-[3px] focus-visible:ring-sidebar-ring/50"
          >
            <span className="grid size-8 shrink-0 place-items-center rounded-lg bg-primary text-sm font-bold text-primary-foreground">
              {initialsOf(associationName)}
            </span>
            <span className="truncate text-sm font-semibold">{associationName}</span>
          </Link>
        )}

        {onToggleCollapsed ? (
          <button
            type="button"
            onClick={onToggleCollapsed}
            aria-expanded={!collapsed}
            aria-label={t(collapsed ? 'Nav_Expand' : 'Nav_Collapse')}
            title={t(collapsed ? 'Nav_Expand' : 'Nav_Collapse')}
            className="grid size-8 shrink-0 place-items-center rounded-md text-muted-foreground outline-none hover:bg-sidebar-accent hover:text-sidebar-accent-foreground focus-visible:ring-[3px] focus-visible:ring-sidebar-ring/50"
          >
            {collapsed ? (
              <ChevronsRightIcon className="size-4" />
            ) : (
              <ChevronsLeftIcon className="size-4" />
            )}
          </button>
        ) : null}
      </div>

      <nav
        data-testid="sidebar-nav"
        aria-label={t('Nav_Menu')}
        className="min-h-0 flex-1 overflow-y-auto p-2"
      >
        {groups.map((group) => (
          <div
            key={group.key}
            className={cn(
              collapsed
                ? 'mt-2 border-t border-sidebar-border pt-2 first:mt-0 first:border-t-0 first:pt-0'
                : 'mt-4 first:mt-2',
            )}
          >
            {group.labelKey && !collapsed ? (
              <p className="px-2 pb-1 text-[11px] font-semibold tracking-wider text-muted-foreground uppercase">
                {t(group.labelKey)}
              </p>
            ) : null}

            <ul className="flex flex-col gap-0.5">
              {group.items.map((item) => (
                <li key={item.to}>
                  <SidebarItem
                    item={item}
                    collapsed={collapsed}
                    open={isSectionOpen(item)}
                    active={itemIsActive(item, location.pathname)}
                    onOpenSection={openSection}
                    onToggleSection={toggleSection}
                    onNavigate={onNavigate}
                  />
                  {!collapsed && isSectionOpen(item) ? (
                    <ul className="mt-1 ml-4 flex flex-col gap-0.5 border-l border-sidebar-border pl-2">
                      {visibleSubItems(item, Boolean(me), me?.roles ?? []).map((subItem) => (
                        <li key={`${item.to}-${subItem.to}`}>
                          <SubNavigationLink subItem={subItem} onNavigate={onNavigate} />
                        </li>
                      ))}
                    </ul>
                  ) : null}
                </li>
              ))}
            </ul>
          </div>
        ))}
      </nav>

      <UserMenu collapsed={collapsed} onNavigate={onNavigate} />
    </div>
  )
}

type SidebarItemProps = {
  item: NavigationItem
  collapsed: boolean
  open: boolean
  active: boolean
  onOpenSection: (item: NavigationItem) => void
  onToggleSection: (item: NavigationItem) => void
  onNavigate?: () => void
}

function SidebarItem({
  item,
  collapsed,
  open,
  active,
  onOpenSection,
  onToggleSection,
  onNavigate,
}: SidebarItemProps) {
  const { t } = useTranslation()
  const Icon = item.icon
  const label = t(item.labelKey)

  return (
    <div
      className={cn(
        'flex items-center rounded-md',
        active && 'bg-sidebar-accent text-sidebar-accent-foreground',
      )}
    >
      <NavLink
        to={item.to}
        // Una sección con subpáginas solo es la página actual en su portada:
        // el `aria-current` es de la subpágina, no de la sección.
        end={item.subItems?.length ? true : item.end}
        onClick={() => {
          onOpenSection(item)
          onNavigate?.()
        }}
        aria-label={collapsed ? label : undefined}
        title={collapsed ? label : undefined}
        className={cn(
          'flex min-w-0 flex-1 items-center gap-2 rounded-md px-2 py-2 text-sm outline-none transition-colors focus-visible:ring-[3px] focus-visible:ring-sidebar-ring/50',
          collapsed && 'justify-center px-0',
          active
            ? 'font-semibold text-sidebar-accent-foreground'
            : 'text-muted-foreground hover:bg-sidebar-accent hover:text-sidebar-accent-foreground',
        )}
      >
        <Icon className="size-5 shrink-0" aria-hidden="true" />
        {collapsed ? null : <span className="truncate">{label}</span>}
      </NavLink>

      {item.subItems?.length && !collapsed ? (
        <button
          type="button"
          onClick={() => onToggleSection(item)}
          aria-expanded={open}
          aria-label={t('Nav_ToggleSection', { p0: label })}
          className="mr-1 grid size-7 shrink-0 place-items-center rounded-md text-muted-foreground outline-none hover:bg-sidebar-accent hover:text-sidebar-accent-foreground focus-visible:ring-[3px] focus-visible:ring-sidebar-ring/50"
        >
          <ChevronDownIcon
            className={cn('size-4 transition-transform', !open && '-rotate-90')}
            aria-hidden="true"
          />
        </button>
      ) : null}
    </div>
  )
}

function SubNavigationLink({
  subItem,
  onNavigate,
}: {
  subItem: NavigationSubItem
  onNavigate?: () => void
}) {
  const { t } = useTranslation()

  return (
    <NavLink
      to={subItem.to}
      end={subItem.end}
      onClick={onNavigate}
      className={({ isActive }) =>
        cn(
          'block rounded-md px-2 py-1.5 text-sm transition-colors outline-none focus-visible:ring-[3px] focus-visible:ring-sidebar-ring/50',
          isActive
            ? 'bg-sidebar-accent font-medium text-sidebar-accent-foreground'
            : 'text-muted-foreground hover:bg-sidebar-accent hover:text-sidebar-accent-foreground',
        )
      }
    >
      {t(subItem.labelKey)}
    </NavLink>
  )
}

function UserMenu({
  collapsed,
  onNavigate,
}: {
  collapsed: boolean
  onNavigate?: () => void
}) {
  const { t, i18n } = useTranslation()
  const { data: me } = useMe()
  const logout = useLogout()
  const displayName = me?.displayName ?? ''
  const currentLanguage: Language = i18n.language === 'ca' ? 'ca' : 'es'

  return (
    <div className="shrink-0 border-t border-sidebar-border p-2">
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <button
            type="button"
            aria-label={displayName || t('Nav_UserMenu')}
            title={displayName || t('Nav_UserMenu')}
            className={cn(
              'flex w-full items-center gap-2 rounded-md text-left outline-none hover:bg-sidebar-accent focus-visible:ring-[3px] focus-visible:ring-sidebar-ring/50',
              collapsed ? 'justify-center p-1' : 'p-2',
            )}
          >
            <span className="grid size-8 shrink-0 place-items-center rounded-full bg-muted text-xs font-bold text-muted-foreground">
              {initialsOf(displayName)}
            </span>
            {collapsed ? null : (
              <span className="min-w-0 flex-1">
                <span className="block truncate text-sm font-medium">{displayName}</span>
                <span className="block truncate text-xs text-muted-foreground">
                  {t(roleLabelKey(me?.roles ?? []))}
                </span>
              </span>
            )}
          </button>
        </DropdownMenuTrigger>

        <DropdownMenuContent side="top" align="start" className="w-56">
          <DropdownMenuLabel className="truncate">
            {displayName || t('Nav_UserMenu')}
          </DropdownMenuLabel>
          <DropdownMenuItem asChild>
            <Link to="/my-data" onClick={onNavigate}>
              {t('Nav_MyData')}
            </Link>
          </DropdownMenuItem>
          <DropdownMenuSeparator />
          <DropdownMenuLabel>{t('Language_Label')}</DropdownMenuLabel>
          <DropdownMenuRadioGroup
            value={currentLanguage}
            onValueChange={(value) => setLanguage(value as Language)}
          >
            {LANGUAGES.map((language) => (
              <DropdownMenuRadioItem key={language} value={language}>
                {t(languageLabelKey[language])}
              </DropdownMenuRadioItem>
            ))}
          </DropdownMenuRadioGroup>
          <DropdownMenuSeparator />
          <DropdownMenuItem variant="destructive" onSelect={() => logout.mutate()}>
            <LogOutIcon />
            {t('Logout_Submit', { ns: 'auth' })}
          </DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>

      {logout.isError ? (
        <p role="alert" className="px-2 pt-2 text-xs text-destructive">
          {t('Logout_Error', { ns: 'auth' })}
        </p>
      ) : null}
    </div>
  )
}
