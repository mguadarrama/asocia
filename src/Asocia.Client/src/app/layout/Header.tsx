import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, NavLink } from 'react-router'
import { LogOutIcon, MenuIcon } from 'lucide-react'

import { useMe } from '@/api/me'
import { usePublicSettings } from '@/api/settings'
import { visibleNavigationItems, navigationItems } from '@/app/navigation'
import { LanguageSwitcher } from '@/app/layout/LanguageSwitcher'
import { Button } from '@/components/ui/button'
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

export function Header() {
  const { t } = useTranslation()
  const { data: me } = useMe()
  const { data: settings } = usePublicSettings()
  const logout = useLogout()
  const [menuOpen, setMenuOpen] = useState(false)

  const items = visibleNavigationItems(navigationItems, Boolean(me), me?.roles ?? [])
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
          {items.map((item) => (
            <NavLink key={item.to} to={item.to} end={item.end} className={navLinkClass}>
              {t(item.labelKey)}
            </NavLink>
          ))}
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
              {items.map((item) => (
                <SheetClose asChild key={item.to}>
                  <NavLink to={item.to} end={item.end} className={navLinkClass}>
                    {t(item.labelKey)}
                  </NavLink>
                </SheetClose>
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
