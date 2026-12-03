import type { ComponentProps, ReactNode } from 'react'
import { useTranslation } from 'react-i18next'

import { translateApiError, translateFieldError } from '@/api/errors'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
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
import { cn } from '@/lib/utils'
import type { FeeChargeResponse } from '@/features/fees/admin/api'
import { formatMoney } from '@/features/fees/format'
import { errorCode } from '@/features/fees/useMyFees'

export function PageHeader({
  title,
  description,
  actions,
}: {
  title: string
  description?: string
  actions?: ReactNode
}) {
  return (
    <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
      <div className="flex min-w-0 flex-col gap-1">
        <h1 className="text-2xl font-semibold tracking-tight break-words">{title}</h1>
        {description ? <p className="text-sm text-muted-foreground">{description}</p> : null}
      </div>
      {actions ? <div className="flex flex-wrap gap-2">{actions}</div> : null}
    </div>
  )
}

/** Carga en forma de tarjetas: sirve para listas y para fichas. */
export function PageSkeleton({ rows = 3 }: { rows?: number }) {
  return (
    <div className="flex flex-col gap-4" aria-hidden="true">
      <Skeleton className="h-9 w-56" />
      <Skeleton className="h-20 w-full" />
      {Array.from({ length: rows }, (_, index) => (
        <Skeleton key={index} className="h-16 w-full" />
      ))}
    </div>
  )
}

export function ErrorState({
  error,
  onRetry,
  retrying = false,
}: {
  error: unknown
  onRetry: () => void
  retrying?: boolean
}) {
  const { t } = useTranslation(['fees', 'common'])

  return (
    <Alert variant="destructive">
      <AlertDescription className="flex flex-col items-start gap-3">
        <p role="alert">{translateApiError(t, { code: errorCode(error) })}</p>
        <Button variant="outline" size="sm" onClick={onRetry} disabled={retrying}>
          {t('common:Common_Retry')}
        </Button>
      </AlertDescription>
    </Alert>
  )
}

export function EmptyState({
  title,
  text,
  children,
}: {
  title: string
  text?: string
  children?: ReactNode
}) {
  return (
    <div className="flex flex-col items-start gap-3 rounded-xl border border-border bg-card p-6 text-card-foreground">
      <p className="font-medium">{title}</p>
      {text ? <p className="text-sm text-muted-foreground">{text}</p> : null}
      {children}
    </div>
  )
}

/** Mensaje de éxito o aviso posterior a una acción. */
export function Notice({ children }: { children: ReactNode }) {
  return (
    <Alert role="status">
      <AlertDescription>
        <p>{children}</p>
      </AlertDescription>
    </Alert>
  )
}

/** Error de una acción con el código ya traducido. */
export function ActionError({ code }: { code: string | null }) {
  const { t } = useTranslation(['fees', 'common'])
  if (!code) {
    return null
  }

  return (
    <Alert variant="destructive">
      <AlertDescription>
        <p role="alert">{translateApiError(t, { code })}</p>
      </AlertDescription>
    </Alert>
  )
}

export function Amount({ value, className }: { value: number; className?: string }) {
  const { i18n } = useTranslation()
  return (
    <span className={cn('tabular-nums', className)}>{formatMoney(value, i18n.language)}</span>
  )
}

const STATUS_LABEL: Record<FeeChargeResponse['status'], string> = {
  Pending: 'Status_Pending',
  PartiallyPaid: 'Status_PartiallyPaid',
  Paid: 'Status_Paid',
  Cancelled: 'Status_Cancelled',
}

export function ChargeStatusBadge({
  status,
  overdue,
}: {
  status: FeeChargeResponse['status']
  overdue: boolean
}) {
  const { t } = useTranslation('fees')

  const variant =
    status === 'Cancelled'
      ? 'outline'
      : overdue
        ? 'destructive'
        : status === 'Paid'
          ? 'secondary'
          : 'default'

  return (
    <Badge variant={variant}>
      {t(STATUS_LABEL[status])}
      {overdue && status !== 'Cancelled' ? ` · ${t('Charges_Overdue')}` : null}
    </Badge>
  )
}

/** Campo de formulario con etiqueta, ayuda y error por código del servidor. */
export function FormField({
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
  const { t } = useTranslation(['fees', 'common'])

  return (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id}>{label}</Label>
      {children}
      {hint ? <p className="text-xs text-muted-foreground">{hint}</p> : null}
      {error ? (
        <p className="text-sm text-destructive" role="alert">
          {translateFieldError(t, error)}
        </p>
      ) : null}
    </div>
  )
}

/** Select nativo con la piel del tema: en el móvil abre el selector del sistema. */
export function NativeSelect({ className, ...props }: ComponentProps<'select'>) {
  return (
    <select
      data-slot="native-select"
      className={cn(
        'flex h-9 w-full min-w-0 rounded-md border border-input bg-transparent px-3 py-1 text-base shadow-xs transition-[color,box-shadow] outline-none',
        'focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50',
        'disabled:pointer-events-none disabled:cursor-not-allowed disabled:opacity-50 md:text-sm',
        className,
      )}
      {...props}
    />
  )
}

/** Área de texto con la piel del tema (no hay componente de shadcn instalado). */
export function TextArea({ className, ...props }: ComponentProps<'textarea'>) {
  return (
    <textarea
      data-slot="text-area"
      className={cn(
        'flex min-h-20 w-full min-w-0 rounded-md border border-input bg-transparent px-3 py-2 text-base shadow-xs transition-[color,box-shadow] outline-none placeholder:text-muted-foreground',
        'focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50',
        'disabled:pointer-events-none disabled:cursor-not-allowed disabled:opacity-50 md:text-sm',
        className,
      )}
      {...props}
    />
  )
}

/**
 * Diálogo de confirmación para las acciones destructivas o irreversibles.
 * El texto de aviso es el mismo que el de la página Razor.
 */
export function ConfirmDialog({
  open,
  onOpenChange,
  title,
  description,
  confirmLabel,
  destructive = false,
  pending = false,
  error,
  onConfirm,
}: {
  open: boolean
  onOpenChange: (open: boolean) => void
  title: string
  description: string
  confirmLabel: string
  destructive?: boolean
  pending?: boolean
  error?: string | null
  onConfirm: () => void
}) {
  const { t } = useTranslation(['fees', 'common'])

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>{description}</DialogDescription>
        </DialogHeader>
        {error ? <ActionError code={error} /> : null}
        <DialogFooter>
          <Button variant="outline" onClick={() => onOpenChange(false)} disabled={pending}>
            {t('common:Ui_Cancel')}
          </Button>
          <Button
            variant={destructive ? 'destructive' : 'default'}
            onClick={onConfirm}
            disabled={pending}
          >
            {confirmLabel}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
