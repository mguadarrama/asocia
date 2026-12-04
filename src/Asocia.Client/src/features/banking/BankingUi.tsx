import { useTranslation } from 'react-i18next'
import { NavLink } from 'react-router'

import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Label } from '@/components/ui/label'
import { Skeleton } from '@/components/ui/skeleton'
import { useCan } from '@/app/permissions'
import { cn } from '@/lib/utils'

const NAV_ITEMS = [
  { to: '/banking', labelKey: 'Nav_Movements', end: true },
  { to: '/banking/import', labelKey: 'Link_Import', permission: 'treasury' as const },
  { to: '/banking/imports', labelKey: 'Link_Imports' },
  { to: '/banking/accounts', labelKey: 'Link_Accounts' },
  { to: '/banking/reconcile', labelKey: 'Reconcile_Title', permission: 'treasuryRead' as const },
]

function navLinkClass({ isActive }: { isActive: boolean }) {
  return cn(
    'rounded-md px-3 py-2 text-sm font-medium transition-colors outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50',
    isActive
      ? 'bg-accent text-accent-foreground'
      : 'text-muted-foreground hover:bg-accent hover:text-accent-foreground',
  )
}

/** Secciones del módulo: la navegación principal solo lleva a Banco. */
export function BankingNav() {
  const { t } = useTranslation('banking')
  const can = useCan()
  const items = NAV_ITEMS.filter((item) => !item.permission || can(item.permission))

  return (
    <nav
      aria-label={t('Banking_Nav')}
      className="flex flex-wrap gap-1 border-b border-border pb-3"
    >
      {items.map((item) => (
        <NavLink key={item.to} to={item.to} end={item.end} className={navLinkClass}>
          {t(item.labelKey)}
        </NavLink>
      ))}
    </nav>
  )
}

export function BankingError({ message, onRetry }: { message: string; onRetry?: () => void }) {
  const { t } = useTranslation('banking')

  return (
    <Alert variant="destructive">
      <AlertDescription className="flex flex-col items-start gap-3">
        <span>{message}</span>
        {onRetry ? (
          <Button variant="outline" size="sm" onClick={onRetry}>
            {t('common:Common_Retry')}
          </Button>
        ) : null}
      </AlertDescription>
    </Alert>
  )
}

export function BankingSkeleton({ rows = 4 }: { rows?: number }) {
  return (
    <div className="flex flex-col gap-2" aria-hidden="true">
      {Array.from({ length: rows }, (_, index) => (
        <Skeleton key={index} className="h-12 w-full" />
      ))}
    </div>
  )
}

export function BankingFieldError({ id, message }: { id: string; message?: string }) {
  if (!message) {
    return null
  }

  return (
    <p id={id} role="alert" className="text-sm text-destructive">
      {message}
    </p>
  )
}

export type BankingSelectOption = {
  value: string
  label: string
  disabled?: boolean
}

type BankingSelectProps = {
  id: string
  label: string
  value: string
  onChange: (value: string) => void
  options: BankingSelectOption[]
  help?: string
  error?: string
  disabled?: boolean
  className?: string
}

/** Select nativo: cabe a 390 px y es fácil de usar en el móvil. */
export function BankingSelect({
  id,
  label,
  value,
  onChange,
  options,
  help,
  error,
  disabled,
  className,
}: BankingSelectProps) {
  return (
    <div className={cn('flex flex-col gap-2', className)}>
      <Label htmlFor={id}>{label}</Label>
      <select
        id={id}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        disabled={disabled}
        aria-invalid={Boolean(error)}
        aria-describedby={error ? `${id}-error` : undefined}
        className="h-9 w-full rounded-md border border-input bg-background px-3 py-2 text-sm shadow-xs outline-none focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-50"
      >
        {options.map((option) => (
          <option key={option.value} value={option.value} disabled={option.disabled}>
            {option.label}
          </option>
        ))}
      </select>
      {help ? <p className="text-sm text-muted-foreground">{help}</p> : null}
      <BankingFieldError id={`${id}-error`} message={error} />
    </div>
  )
}
