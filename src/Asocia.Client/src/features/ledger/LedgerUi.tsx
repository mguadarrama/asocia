import type { ComponentProps, ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { NavLink } from 'react-router'

import { useCan, type Permission } from '@/app/permissions'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { Label } from '@/components/ui/label'
import { Skeleton } from '@/components/ui/skeleton'
import { formatMoney } from '@/features/ledger/format'
import { cn } from '@/lib/utils'

type LedgerNavItem = {
  to: string
  labelKey: string
  permission: Permission
  end?: boolean
}

const NAV_ITEMS: LedgerNavItem[] = [
  { to: '/ledger/cash', labelKey: 'Nav_Cash', permission: 'treasuryRead' },
  { to: '/ledger/documents', labelKey: 'Link_Documents', permission: 'treasuryRead' },
  { to: '/ledger/accounts', labelKey: 'Nav_CashAccounts', permission: 'treasuryRead' },
  { to: '/ledger/categories', labelKey: 'Link_Categories', permission: 'treasuryRead' },
  { to: '/ledger/classify', labelKey: 'Link_Classify', permission: 'treasuryRead' },
  { to: '/ledger/movements', labelKey: 'Link_Movements', permission: 'treasuryRead' },
  { to: '/ledger/rules', labelKey: 'Link_Rules', permission: 'treasuryRead' },
  { to: '/ledger/statement', labelKey: 'Link_Statement', permission: 'treasuryRead' },
  { to: '/ledger/export', labelKey: 'Link_Export', permission: 'treasuryRead' },
]

function navLinkClass({ isActive }: { isActive: boolean }) {
  return cn(
    'rounded-md px-3 py-2 text-sm font-medium transition-colors outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50',
    isActive
      ? 'bg-accent text-accent-foreground'
      : 'text-muted-foreground hover:bg-accent hover:text-accent-foreground',
  )
}

/** Secciones del módulo: la navegación principal solo lleva a Contabilidad. */
export function LedgerNav() {
  const { t } = useTranslation('ledger')
  const can = useCan()

  const items = NAV_ITEMS.filter((item) => can(item.permission))

  return (
    <nav
      aria-label={t('Nav_Ledger')}
      className="flex flex-wrap gap-1 border-b border-border pb-3 print:hidden"
    >
      {items.map((item) => (
        <NavLink key={item.to} to={item.to} end={item.end} className={navLinkClass}>
          {t(item.labelKey)}
        </NavLink>
      ))}
    </nav>
  )
}

export function LedgerError({ message, onRetry }: { message: string; onRetry?: () => void }) {
  const { t } = useTranslation('ledger')

  return (
    <Alert variant="destructive">
      <AlertDescription className="flex flex-col items-start gap-3">
        <span role="alert">{message}</span>
        {onRetry ? (
          <Button variant="outline" size="sm" onClick={onRetry}>
            {t('common:Common_Retry')}
          </Button>
        ) : null}
      </AlertDescription>
    </Alert>
  )
}

export function LedgerSkeleton({ rows = 4 }: { rows?: number }) {
  return (
    <div className="flex flex-col gap-2" aria-hidden="true">
      {Array.from({ length: rows }, (_, index) => (
        <Skeleton key={index} className="h-12 w-full" />
      ))}
    </div>
  )
}

export function LedgerFieldError({ id, message }: { id: string; message?: string }) {
  if (!message) {
    return null
  }

  return (
    <p id={id} role="alert" className="text-sm text-destructive">
      {message}
    </p>
  )
}

/** Campo de formulario con etiqueta, pista y error ya traducido. */
export function LedgerField({
  id,
  label,
  hint,
  error,
  children,
}: {
  id: string
  label: string
  hint?: string
  error?: string
  children: ReactNode
}) {
  return (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id}>{label}</Label>
      {children}
      {hint ? <p className="text-xs text-muted-foreground">{hint}</p> : null}
      <LedgerFieldError id={`${id}-error`} message={error} />
    </div>
  )
}

/** Select nativo: cabe a 390 px y en el móvil abre el selector del sistema. */
export function LedgerSelect({ className, ...props }: ComponentProps<'select'>) {
  return (
    <select
      data-slot="ledger-select"
      className={cn(
        'flex h-9 w-full min-w-0 rounded-md border border-input bg-background px-3 py-1 text-base shadow-xs transition-[color,box-shadow] outline-none',
        'focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50',
        'disabled:pointer-events-none disabled:cursor-not-allowed disabled:opacity-50 md:text-sm',
        className,
      )}
      {...props}
    />
  )
}

/** Importe con el idioma activo, con los negativos marcados en el tema. */
export function Amount({ value, className }: { value: number; className?: string }) {
  const { i18n } = useTranslation()
  return (
    <span className={cn('tabular-nums', value < 0 && 'text-destructive', className)}>
      {formatMoney(value, i18n.language)}
    </span>
  )
}

/** Mensaje de éxito o aviso posterior a una acción. */
export function LedgerNotice({ children }: { children: ReactNode }) {
  return (
    <Alert role="status">
      <AlertDescription>
        <p>{children}</p>
      </AlertDescription>
    </Alert>
  )
}

/**
 * Diálogo de confirmación para las acciones destructivas. El texto de aviso
 * es el mismo que el de la página Razor.
 */
export function ConfirmDialog({
  open,
  onOpenChange,
  title,
  description,
  confirmLabel,
  pending = false,
  error,
  onConfirm,
}: {
  open: boolean
  onOpenChange: (open: boolean) => void
  title: string
  description: string
  confirmLabel: string
  pending?: boolean
  error?: string | null
  onConfirm: () => void
}) {
  const { t } = useTranslation('ledger')

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>{description}</DialogDescription>
        </DialogHeader>
        {error ? (
          <Alert variant="destructive">
            <AlertDescription>
              <p role="alert">{error}</p>
            </AlertDescription>
          </Alert>
        ) : null}
        <DialogFooter>
          <Button variant="outline" onClick={() => onOpenChange(false)} disabled={pending}>
            {t('common:Ui_Cancel')}
          </Button>
          <Button variant="destructive" onClick={onConfirm} disabled={pending}>
            {confirmLabel}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
