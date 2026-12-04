import { useState, type FormEvent, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'

import { translateFieldError } from '@/api/errors'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog'
import { MembersError, MembersSkeleton, TextField } from '@/features/members/MembersUi'
import {
  fieldErrors,
  firstFieldError,
  otherFieldErrors,
  useMemberErrorMessage,
} from '@/features/members/errors'
import {
  formatAmount,
  formatAmountInput,
  formatDate,
  parseAmountInput,
} from '@/features/members/format'
import {
  useAddCapitalEntry,
  useDeleteCapitalEntry,
  useMemberCapital,
  useUpdateCapitalEntry,
} from '@/features/members/api'
import type { CapitalEntry } from '@/features/members/types'

function pad(value: number): string {
  return String(value).padStart(2, '0')
}

/** Fecha de hoy del navegador en `yyyy-MM-dd`, como el campo `date`. */
function todayIso(): string {
  const now = new Date()
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`
}

/** El error que no pertenece a ningun campo del formulario. */
function useGlobalCapitalError(error: unknown, knownFields: string[]) {
  const { t } = useTranslation('members')
  const errorMessage = useMemberErrorMessage()
  const codes = otherFieldErrors(fieldErrors(error), knownFields)

  if (codes.length > 0) {
    return translateFieldError(t, codes[0])
  }

  if (error && Object.keys(fieldErrors(error)).length === 0) {
    return errorMessage(error)
  }

  return null
}

/**
 * Bloque de capital social de la ficha (solo cooperativas): saldo,
 * movimientos y, para el Tesorero y el Admin, apuntar, corregir y borrar.
 */
export function CapitalSection({
  memberId,
  canManage,
}: {
  memberId: number
  canManage: boolean
}) {
  const { t, i18n } = useTranslation('members')
  const capital = useMemberCapital(memberId)
  const errorMessage = useMemberErrorMessage()

  return (
    <section className="flex flex-col gap-3">
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <h3 className="text-lg font-semibold tracking-tight">{t('Capital_Title')}</h3>
        {capital.data ? (
          <p className="text-sm font-medium">
            {t('Capital_Balance', {
              p0: formatAmount(capital.data.balance, i18n.language),
            })}
          </p>
        ) : null}
      </div>

      {capital.isPending ? <MembersSkeleton rows={2} /> : null}

      {capital.isError ? (
        <MembersError
          message={errorMessage(capital.error)}
          onRetry={() => void capital.refetch()}
        />
      ) : null}

      {capital.data ? (
        <>
          {capital.data.entries.length === 0 ? (
            <p className="text-sm text-muted-foreground">{t('Capital_Empty')}</p>
          ) : (
            <ul className="flex flex-col gap-2">
              {capital.data.entries.map((entry) => (
                <li
                  key={entry.id}
                  className="flex flex-col gap-2 rounded-md border border-border px-3 py-2 text-sm sm:flex-row sm:items-center sm:justify-between"
                >
                  <div className="flex flex-col gap-0.5">
                    <span className="font-medium">
                      {formatDate(entry.entryDate)} · {formatAmount(entry.amount, i18n.language)}
                    </span>
                    <span className="text-muted-foreground">
                      {entry.concept ?? t('Capital_NoConcept')}
                      {entry.recordedByName
                        ? ` · ${t('Capital_RecordedBy', { p0: entry.recordedByName })}`
                        : ''}
                    </span>
                  </div>

                  {canManage ? (
                    <div className="flex flex-wrap gap-2">
                      <CapitalEntryDialog
                        memberId={memberId}
                        entry={entry}
                        trigger={(open) => (
                          <Button
                            type="button"
                            size="sm"
                            variant="secondary"
                            onClick={open}
                          >
                            {t('Action_Correct')}
                          </Button>
                        )}
                      />
                      <CapitalDeleteDialog memberId={memberId} entry={entry} />
                    </div>
                  ) : null}
                </li>
              ))}
            </ul>
          )}

          {canManage ? (
            <div>
              <CapitalEntryDialog
                memberId={memberId}
                trigger={(open) => (
                  <Button type="button" onClick={open}>
                    {t('Action_AddCapital')}
                  </Button>
                )}
              />
            </div>
          ) : null}
        </>
      ) : null}
    </section>
  )
}

function CapitalEntryDialog({
  memberId,
  entry,
  trigger,
}: {
  memberId: number
  entry?: CapitalEntry
  trigger: (open: () => void) => ReactNode
}) {
  const { t } = useTranslation('members')
  const [open, setOpen] = useState(false)
  const [entryDate, setEntryDate] = useState(entry?.entryDate ?? todayIso())
  const [amount, setAmount] = useState(
    entry ? formatAmountInput(entry.amount) : '',
  )
  const [concept, setConcept] = useState(entry?.concept ?? '')
  const [amountError, setAmountError] = useState<string | null>(null)

  const add = useAddCapitalEntry(memberId)
  const update = useUpdateCapitalEntry(memberId)
  const mutation = entry ? update : add
  const errors = fieldErrors(mutation.error)
  const globalError = useGlobalCapitalError(mutation.error, [
    'entryDate',
    'amount',
    'concept',
  ])

  function handleOpenChange(next: boolean) {
    setOpen(next)
    if (!next) {
      mutation.reset()
      setAmountError(null)
      setEntryDate(entry?.entryDate ?? todayIso())
      setAmount(entry ? formatAmountInput(entry.amount) : '')
      setConcept(entry?.concept ?? '')
    }
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const parsed = parseAmountInput(amount)
    if (parsed === null || parsed === undefined || parsed === 0) {
      setAmountError(
        parsed === undefined ? t('Capital_Amount_Invalid') : t('Capital_Amount_Required'),
      )
      return
    }

    setAmountError(null)
    const body = {
      entryDate,
      amount: parsed,
      concept: concept.trim() || null,
    }

    const onSuccess = () => handleOpenChange(false)

    if (entry) {
      update.mutate({ ...body, entryId: entry.id }, { onSuccess })
    } else {
      add.mutate(body, { onSuccess })
    }
  }

  const amountFieldError = amountError
    ? amountError
    : firstFieldError(errors, 'amount')
      ? translateFieldError(t, firstFieldError(errors, 'amount')!)
      : undefined

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogTrigger asChild>{trigger(() => setOpen(true))}</DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>
            {entry ? t('Title_CorrectCapital') : t('Title_AddCapital')}
          </DialogTitle>
          <DialogDescription>{t('Capital_Form_Info')}</DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="flex flex-col gap-4">
          {globalError ? (
            <Alert variant="destructive">
              <AlertDescription>{globalError}</AlertDescription>
            </Alert>
          ) : null}

          <TextField
            id="capital-entry-date"
            label={t('Capital_Field_Date')}
            type="date"
            value={entryDate}
            onChange={setEntryDate}
            required
            error={
              firstFieldError(errors, 'entryDate')
                ? translateFieldError(t, firstFieldError(errors, 'entryDate')!)
                : undefined
            }
          />

          <TextField
            id="capital-entry-amount"
            label={t('Capital_Field_Amount')}
            value={amount}
            onChange={setAmount}
            inputMode="decimal"
            help={t('Capital_Field_Amount_Help')}
            required
            error={amountFieldError}
          />

          <TextField
            id="capital-entry-concept"
            label={t('Capital_Field_Concept')}
            value={concept}
            onChange={setConcept}
            maxLength={500}
            error={
              firstFieldError(errors, 'concept')
                ? translateFieldError(t, firstFieldError(errors, 'concept')!)
                : undefined
            }
          />

          <DialogFooter>
            <DialogClose asChild>
              <Button type="button" variant="outline">
                {t('Action_Cancel')}
              </Button>
            </DialogClose>
            <Button
              type="submit"
              disabled={mutation.isPending || !entryDate || !amount.trim()}
            >
              {entry ? t('Action_Save') : t('Action_Add')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

function CapitalDeleteDialog({
  memberId,
  entry,
}: {
  memberId: number
  entry: CapitalEntry
}) {
  const { t, i18n } = useTranslation('members')
  const [open, setOpen] = useState(false)
  const remove = useDeleteCapitalEntry(memberId)
  const errorMessage = useMemberErrorMessage()

  function handleOpenChange(next: boolean) {
    setOpen(next)
    if (!next) {
      remove.reset()
    }
  }

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogTrigger asChild>
        <Button
          type="button"
          size="sm"
          variant="secondary"
          onClick={() => setOpen(true)}
        >
          {t('Action_Delete')}
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t('Title_DeleteCapital')}</DialogTitle>
          <DialogDescription>
            {t('Capital_Delete_Confirm', {
              p0: formatDate(entry.entryDate),
              p1: formatAmount(entry.amount, i18n.language),
            })}
          </DialogDescription>
        </DialogHeader>

        {remove.isError ? (
          <Alert variant="destructive">
            <AlertDescription>{errorMessage(remove.error)}</AlertDescription>
          </Alert>
        ) : null}

        <DialogFooter>
          <DialogClose asChild>
            <Button type="button" variant="outline">
              {t('Action_Cancel')}
            </Button>
          </DialogClose>
          <Button
            type="button"
            disabled={remove.isPending}
            onClick={() => remove.mutate(entry.id, { onSuccess: () => setOpen(false) })}
          >
            {t('Action_Delete')}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
