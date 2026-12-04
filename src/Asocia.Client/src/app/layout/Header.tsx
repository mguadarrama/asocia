import { useTranslation } from 'react-i18next'
import { MenuIcon } from 'lucide-react'

import { initialsOf } from '@/app/navigation'
import { Button } from '@/components/ui/button'

type HeaderProps = {
  /** Título de la página actual (la última miga). */
  title: string
  displayName?: string | null
  onOpenMenu: () => void
}

/**
 * Cabecera fina del móvil: abre el panel lateral, enseña dónde estás y las
 * iniciales del socio. En escritorio manda la columna lateral.
 */
export function Header({ title, displayName, onOpenMenu }: HeaderProps) {
  const { t } = useTranslation()

  return (
    <header className="sticky top-0 z-40 flex h-14 items-center gap-2 border-b border-border bg-background/95 px-3 backdrop-blur md:hidden">
      <Button variant="ghost" size="icon" onClick={onOpenMenu} aria-label={t('Nav_Menu')}>
        <MenuIcon />
      </Button>
      <span className="min-w-0 flex-1 truncate text-sm font-semibold">{title}</span>
      <Button
        variant="ghost"
        size="icon"
        onClick={onOpenMenu}
        aria-label={displayName || t('Nav_UserMenu')}
        title={displayName ?? undefined}
      >
        <span className="grid size-7 place-items-center rounded-full bg-muted text-[11px] font-bold text-muted-foreground">
          {initialsOf(displayName)}
        </span>
      </Button>
    </header>
  )
}
