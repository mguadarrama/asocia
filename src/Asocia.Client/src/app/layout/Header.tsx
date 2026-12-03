import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, NavLink, useLocation } from 'react-router'
import { ChevronDownIcon, LogOutIcon, MenuIcon } from 'lucide-react'

import { useMe } from '@/api/me'
import { usePublicSettings } from '@/api/settings'
import {
  primaryNavigationItems,
  visibleNavigationGroups,
  visibleNavigationItems,
  type NavigationItem,
} from '@/app/navigation'
import { LanguageSwitcher } from '@/app/layout/LanguageSwitcher'
import { Button } from '@/components/ui/button'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import {
  Sheet,
  SheetClose,
  SheetContent,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from '@/components/ui/sheet'
import { cn } from '@/lib/utils'
import { useLogout } from '@/features/auth/useLogout'

function navLinkClass({ isActive }: { isActive: boolean }) {
  return cn(
    'rounded-md px-3 py-2 text-sm font-medium transition-colors outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50',
    isActive
      ? 'bg-accent text-accent-foreground'
      : 'text-muted-foreground hover:bg-accent hover:text-accent-foreground',
  )
}

/** Marca el grupo cuando la ruta actual cuelga de cualquiera de sus entradas. */
function groupIsActive(items: NavigationItem[], pathname: string): boolean {
  return items.some(
    (item) => pathname === item.to || pathname.startsWith(`${item.to}/`),
  )
}

export function Header() {
  const { t } = useTranslation()
  const { data: me } = useMe()
  const { data: settings } = usePublicSettings()
  const logout = useLogout()
  const location = useLocation()
  const [menuOpen, setMenuOpen] = useState(false)

  const primary = visibleNavigationItems(
    primaryNavigationItems,
    Boolean(me),
    me?.roles ?? [],
  )
  const groups = visibleNavigationGroups(Boolean(me), me?.roles ?? [])
  const associationName = settings?.associationName ?? t('App_Name')

  return (
    <header className="sticky top-0 z-40 border-b border-border bg-background/95 backdrop-blur">
      <div className="mx-auto flex h-14 w-full max-w-5xl items-center gap-2 px-4 md:px-6">
        <Link
          to="/"
          className="min-w-0 flex-1 truncate text-base font-semibold outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50"
        >
          {associationName}
        </Link>

        <nav aria-label={t('Nav_Menu')} className="hidden items-center gap-1 md:flex">
          {primary.map((item) => (
            <NavLink key={item.to} to={item.to} end={item.end} className={navLinkClass}>
              {t(item.labelKey)}
            </NavLink>
          ))}

          {groups.map((group) =>
            group.items.length === 1 ? (
              <NavLink
                key={group.key}
                to={group.items[0].to}
                end={group.items[0].end}
                className={navLinkClass}
              >
                {t(group.items[0].labelKey)}
              </NavLink>
            ) : (
              <DropdownMenu key={group.key}>
                <DropdownMenuTrigger asChild>
                  <Button
                    variant="ghost"
                    size="sm"
                    className={cn(
                      'gap-1 text-muted-foreground',
                      groupIsActive(group.items, location.pathname) &&
                        'bg-accent text-accent-foreground',
                    )}
                  >
                    {t(group.labelKey)}
                    <ChevronDownIcon className="size-4" />
                  </Button>
                </DropdownMenuTrigger>
                <DropdownMenuContent align="start">
                  {group.items.map((item) => (
                    <DropdownMenuItem key={item.to} asChild>
                      <NavLink to={item.to} end={item.end}>
                        {t(item.labelKey)}
                      </NavLink>
                    </DropdownMenuItem>
                  ))}
                </DropdownMenuContent>
              </DropdownMenu>
            ),
          )}
        </nav>

        <LanguageSwitcher />

        <Button
          variant="ghost"
          size="sm"
          onClick={() => logout.mutate()}
          disabled={logout.isPending}
          aria-label={t('Logout_Submit', { ns: 'auth' })}
        >
          <LogOutIcon />
          <span className="hidden sm:inline">{t('Logout_Submit', { ns: 'auth' })}</span>
        </Button>

        <Sheet open={menuOpen} onOpenChange={setMenuOpen}>
          <SheetTrigger asChild>
            <Button variant="ghost" size="icon" className="md:hidden" aria-label={t('Nav_Menu')}>
              <MenuIcon />
            </Button>
          </SheetTrigger>
          <SheetContent side="right" className="w-4/5">
            <SheetHeader>
              <SheetTitle>{associationName}</SheetTitle>
            </SheetHeader>
            <nav aria-label={t('Nav_Menu')} className="flex flex-col gap-1 px-2">
              {primary.map((item) => (
                <SheetClose asChild key={item.to}>
                  <NavLink to={item.to} end={item.end} className={navLinkClass}>
                    {t(item.labelKey)}
                  </NavLink>
                </SheetClose>
              ))}

              {groups.map((group) => (
                <div key={group.key} className="flex flex-col gap-1">
                  {group.items.length > 1 ? (
                    <span className="px-3 pt-3 text-xs font-semibold tracking-wide text-muted-foreground uppercase">
                      {t(group.labelKey)}
                    </span>
                  ) : null}
                  {group.items.map((item) => (
                    <SheetClose asChild key={item.to}>
                      <NavLink to={item.to} end={item.end} className={navLinkClass}>
                        {t(item.labelKey)}
                      </NavLink>
                    </SheetClose>
                  ))}
                </div>
              ))}
            </nav>
            <div className="mt-auto border-t border-border p-4">
              <Button
                variant="outline"
                className="w-full justify-start"
                onClick={() => {
                  setMenuOpen(false)
                  logout.mutate()
                }}
                disabled={logout.isPending}
              >
                <LogOutIcon />
                {t('Logout_Submit', { ns: 'auth' })}
              </Button>
            </div>
          </SheetContent>
        </Sheet>
      </div>

      {logout.isError ? (
        <div className="mx-auto w-full max-w-5xl px-4 pb-2 md:px-6">
          <p role="alert" className="text-sm text-destructive">
            {t('Logout_Error', { ns: 'auth' })}
          </p>
        </div>
      ) : null}
    </header>
  )
}
