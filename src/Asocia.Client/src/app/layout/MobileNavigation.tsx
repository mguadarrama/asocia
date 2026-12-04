import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { NavLink, useLocation } from 'react-router'

import { useMe } from '@/api/me'
import { Header } from '@/app/layout/Header'
import { SidebarContent } from '@/app/layout/Sidebar'
import { navigationBreadcrumbKeys, mobileNavigation } from '@/app/navigation'
import { Sheet, SheetContent, SheetHeader, SheetTitle } from '@/components/ui/sheet'
import { cn } from '@/lib/utils'

/** Cabecera, panel lateral y barra de abajo del móvil. */
export function MobileNavigation() {
  const { t } = useTranslation()
  const { data: me } = useMe()
  const { pathname } = useLocation()
  const [open, setOpen] = useState(false)
  const keys = navigationBreadcrumbKeys(pathname)
  const title = keys.length > 0 ? t(keys[keys.length - 1]) : t('App_Name')

  useEffect(() => {
    setOpen(false)
  }, [pathname])

  return (
    <>
      <Header
        title={title}
        displayName={me?.displayName}
        onOpenMenu={() => setOpen(true)}
      />
      <MobileBottomNav onMore={() => setOpen(true)} />
      <Sheet open={open} onOpenChange={setOpen}>
        <SheetContent side="left" className="w-4/5 gap-0 p-0 sm:max-w-xs">
          <SheetHeader className="sr-only">
            <SheetTitle>{t('Nav_Menu')}</SheetTitle>
          </SheetHeader>
          <SidebarContent collapsed={false} onNavigate={() => setOpen(false)} />
        </SheetContent>
      </Sheet>
    </>
  )
}

export function MobileBottomNav({ onMore }: { onMore: () => void }) {
  const { t } = useTranslation()
  const { data: me } = useMe()
  const entries = mobileNavigation(me?.roles ?? [])

  return (
    <nav
      data-testid="bottom-nav"
      aria-label={t('Nav_QuickAccess')}
      className="fixed inset-x-0 bottom-0 z-40 flex border-t border-border bg-background pb-[env(safe-area-inset-bottom)] md:hidden"
    >
      {entries.map((entry) =>
        entry.kind === 'more' ? (
          <button
            key="more"
            type="button"
            onClick={onMore}
            className="flex flex-1 flex-col items-center gap-0.5 px-1 py-2 text-[11px] text-muted-foreground outline-none hover:text-foreground focus-visible:ring-[3px] focus-visible:ring-ring/50"
          >
            <entry.icon className="size-5" aria-hidden="true" />
            <span>{t(entry.labelKey)}</span>
          </button>
        ) : (
          <NavLink
            key={entry.to}
            to={entry.to}
            end={entry.to === '/'}
            className={({ isActive }) =>
              cn(
                'flex flex-1 flex-col items-center gap-0.5 px-1 py-2 text-[11px] outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50',
                isActive
                  ? 'font-semibold text-foreground'
                  : 'text-muted-foreground hover:text-foreground',
              )
            }
          >
            <entry.icon className="size-5" aria-hidden="true" />
            <span>{t(entry.labelKey)}</span>
          </NavLink>
        ),
      )}
    </nav>
  )
}
