import { useTranslation } from 'react-i18next'

import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'

export function MembersError({ message, onRetry }: { message: string; onRetry?: () => void }) {
  const { t } = useTranslation('members')

  return (
    <Alert variant="destructive">
      <AlertDescription className="flex flex-col items-start gap-3">
        <span>{message}</span>
        {onRetry ? (
          <Button variant="outline" size="sm" onClick={onRetry}>
            {t('Action_Retry')}
          </Button>
        ) : null}
      </AlertDescription>
    </Alert>
  )
}

export function MembersSkeleton({ rows = 4 }: { rows?: number }) {
  return (
    <div className="flex flex-col gap-2" aria-hidden="true">
      {Array.from({ length: rows }, (_, index) => (
        <Skeleton key={index} className="h-10 w-full" />
      ))}
    </div>
  )
}

export function MemberDetailsSkeleton() {
  return (
    <div className="flex flex-col gap-4" aria-hidden="true">
      <Skeleton className="h-7 w-48" />
      <Skeleton className="h-4 w-full max-w-md" />
      <Skeleton className="h-4 w-full max-w-sm" />
      <Skeleton className="h-4 w-full max-w-lg" />
      <Skeleton className="h-4 w-full max-w-xs" />
    </div>
  )
}

export function FieldError({ id, message }: { id: string; message?: string }) {
  if (!message) {
    return null
  }

  return (
    <p id={id} role="alert" className="text-sm text-destructive">
      {message}
    </p>
  )
}

type TextFieldProps = {
  id: string
  label: string
  value: string
  onChange: (value: string) => void
  error?: string
  help?: string
  type?: 'text' | 'email' | 'tel' | 'number' | 'date'
  inputMode?: 'text' | 'numeric' | 'decimal'
  maxLength?: number
  min?: number
  required?: boolean
  readOnly?: boolean
  autoComplete?: string
  disabled?: boolean
}

export function TextField({
  id,
  label,
  value,
  onChange,
  error,
  help,
  type = 'text',
  inputMode,
  maxLength,
  min,
  required,
  readOnly,
  autoComplete,
  disabled,
}: TextFieldProps) {
  return (
    <div className="flex flex-col gap-2">
      <Label htmlFor={id}>{label}</Label>
      <Input
        id={id}
        type={type}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        inputMode={inputMode}
        maxLength={maxLength}
        min={min}
        required={required}
        readOnly={readOnly}
        autoComplete={autoComplete}
        disabled={disabled}
        aria-invalid={Boolean(error)}
        aria-describedby={error ? `${id}-error` : undefined}
        className={cn(readOnly && 'bg-muted text-muted-foreground')}
      />
      {help ? <p className="text-sm text-muted-foreground">{help}</p> : null}
      <FieldError id={`${id}-error`} message={error} />
    </div>
  )
}

export type SelectOption = {
  value: string
  label: string
}

type SelectFieldProps = {
  id: string
  label: string
  value: string
  onChange: (value: string) => void
  options: SelectOption[]
  error?: string
  help?: string
  required?: boolean
  disabled?: boolean
}

export function SelectField({
  id,
  label,
  value,
  onChange,
  options,
  error,
  help,
  required,
  disabled,
}: SelectFieldProps) {
  return (
    <div className="flex flex-col gap-2">
      <Label htmlFor={id}>{label}</Label>
      <select
        id={id}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        required={required}
        disabled={disabled}
        aria-invalid={Boolean(error)}
        aria-describedby={error ? `${id}-error` : undefined}
        className="h-9 w-full rounded-md border border-input bg-background px-3 py-2 text-sm shadow-xs outline-none focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-50"
      >
        {options.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
      {help ? <p className="text-sm text-muted-foreground">{help}</p> : null}
      <FieldError id={`${id}-error`} message={error} />
    </div>
  )
}
