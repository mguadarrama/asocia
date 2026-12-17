import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useParams } from 'react-router'

import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'
import { useCan } from '@/app/permissions'
import {
  ActionError,
  Amount,
  ChargeStatusBadge,
  ConfirmDialog,
  EmptyState,
  ErrorState,
  FormField,
  PageHeader,
  PageSkeleton,
} from '@/features/fees/admin/components'
import {
  useCancelFeeCharge,
  useFeeCharge,
  useRemovePayment,
  useUndoReconciliation,
} from '@/features/fees/admin/api'
import {
  AnnulReceiptButton,
  DownloadReceiptButton,
  ReceiptSummaryLine,
} from '@/features/fees/admin/Receipt'
import { formatConcept, formatInstant } from '@/features/fees/admin/format'
import { formatDate } from '@/features/fees/format'
import { errorCode } from '@/features/fees/useMyFees'

type ConfirmAction =
  | { kind: 'cancel' }
  | { kind: 'remove'; paymentId: number }
  | { kind: 'undo'; paymentId: number }

export function ChargeDetailsPage() {
  const { t, i18n } = useTranslation(['fees', 'common'])
  const params = useParams()
  const id = params.id && /^\d+$/.test(params.id) ? Number(params.id) : null
  const can = useCan()
  const canOperate = can('treasury')

  const chargeQuery = useFeeCharge(id)
  const cancelCharge = useCancelFeeCharge(id ?? 0)
  const removePayment = useRemovePayment(id ?? 0)
  const undoReconciliation = useUndoReconciliation(id ?? 0)

  const [reason, setReason] = useState('')
  const [reasonError, setReasonError] = useState<string | null>(null)
  const [confirm, setConfirm] = useState<ConfirmAction | null>(null)
  const [actionError, setActionError] = useState<string | null>(null)

  const header = <PageHeader title={t('Details_Title')} />

  if (id === null) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <EmptyState title={t('errors.fees.charge_not_found', { ns: 'common' })} />
      </div>
    )
  }

  if (chargeQuery.isPending) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <PageSkeleton rows={2} />
      </div>
    )
  }

  if (chargeQuery.isError || !chargeQuery.data) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <ErrorState
          error={chargeQuery.error}
          onRetry={() => void chargeQuery.refetch()}
          retrying={chargeQuery.isFetching}
        />
      </div>
    )
  }

  const charge = chargeQuery.data
  const cancelled = charge.status === 'Cancelled'
  const pending = cancelCharge.isPending || removePayment.isPending || undoReconciliation.isPending

  async function confirmAction() {
    if (!confirm) {
      return
    }

    setActionError(null)

    if (confirm.kind === 'cancel') {
      const trimmed = reason.trim()
      if (trimmed.length === 0) {
        setReasonError('required')
        return
      }
      if (trimmed.length > 500) {
        setReasonError('max_length')
        return
      }
      setReasonError(null)
      try {
        await cancelCharge.mutateAsync(trimmed)
        setConfirm(null)
        setReason('')
      } catch (error) {
        setActionError(errorCode(error))
      }
      return
    }

    try {
      if (confirm.kind === 'remove') {
        await removePayment.mutateAsync(confirm.paymentId)
      } else {
        await undoReconciliation.mutateAsync(confirm.paymentId)
      }
      setConfirm(null)
    } catch (error) {
      setActionError(errorCode(error))
    }
  }

  function dialogText(action: ConfirmAction | null) {
    if (action?.kind === 'undo') {
      return {
        title: t('Details_Action_UndoReconciliation'),
        description: t('Details_Remove_Confirm'),
      }
    }
    if (action?.kind === 'remove') {
      return { title: t('Action_RemovePayment'), description: t('Details_Remove_Confirm') }
    }
    return { title: t('Action_CancelCharge'), description: t('Details_Cancel_Confirm') }
  }

  const dialog = dialogText(confirm)

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t('Details_Title')}
        actions={
          cancelled || !canOperate ? undefined : (
            <Button asChild>
              <Link to={`/fees/charges/${charge.id}/payment`}>{t('Action_RecordPayment')}</Link>
            </Button>
          )
        }
      />

      <ActionError code={confirm === null ? actionError : null} />

      <Card>
        <CardContent>
          <dl className="grid gap-x-6 gap-y-3 text-sm sm:grid-cols-2">
            <div className="flex flex-col">
              <dt className="text-muted-foreground">{t('Charges_Column_Member')}</dt>
              <dd>
                <Link
                  to={`/fees/members/${charge.memberId}`}
                  className="underline-offset-4 hover:underline"
                >
                  {charge.memberName}
                  {charge.memberNumber !== null ? ` (${charge.memberNumber})` : ''}
                </Link>
              </dd>
            </div>
            <div className="flex flex-col">
              <dt className="text-muted-foreground">{t('Charges_Column_Concept')}</dt>
              <dd>{formatConcept(charge.concept, i18n.language)}</dd>
            </div>
            <div className="flex flex-col">
              <dt className="text-muted-foreground">{t('Charges_Column_Amount')}</dt>
              <dd>
                <Amount value={charge.amount} />
              </dd>
            </div>
            <div className="flex flex-col">
              <dt className="text-muted-foreground">{t('Charges_Column_Paid')}</dt>
              <dd>
                <Amount value={charge.paid} />
              </dd>
            </div>
            <div className="flex flex-col">
              <dt className="text-muted-foreground">{t('Charges_Column_Pending')}</dt>
              <dd>
                <Amount value={charge.pending} />
              </dd>
            </div>
            <div className="flex flex-col">
              <dt className="text-muted-foreground">{t('Charges_Column_DueDate')}</dt>
              <dd>{formatDate(charge.dueDate, i18n.language)}</dd>
            </div>
            <div className="flex flex-col">
              <dt className="text-muted-foreground">{t('Charges_Column_Status')}</dt>
              <dd>
                <ChargeStatusBadge status={charge.status} overdue={charge.overdue} />
              </dd>
            </div>
          </dl>

          {cancelled ? (
            <p className="mt-4 text-sm text-muted-foreground">
              {t('Details_Cancelled_Label', {
                p0: charge.cancelledAtUtc
                  ? formatInstant(charge.cancelledAtUtc, i18n.language)
                  : '',
                p1: charge.cancelReason ?? '',
              })}
            </p>
          ) : null}
        </CardContent>
      </Card>

      <section className="flex flex-col gap-3">
        <h2 className="text-lg font-semibold">{t('Details_Payments_Title')}</h2>

        {charge.payments.length === 0 ? (
          <p className="text-sm text-muted-foreground">{t('Details_NoPayments')}</p>
        ) : (
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{t('Charges_Column_Date')}</TableHead>
                <TableHead className="text-right">{t('Charges_Column_Amount')}</TableHead>
                <TableHead>{t('Charges_Column_Method')}</TableHead>
                <TableHead>{t('Charges_Column_Notes')}</TableHead>
                {canOperate ? <TableHead>{t('Charges_Column_Actions')}</TableHead> : null}
              </TableRow>
            </TableHeader>
            <TableBody>
              {charge.payments.map((payment) => (
                <TableRow key={payment.id}>
                  <TableCell>{formatDate(payment.paidOn, i18n.language)}</TableCell>
                  <TableCell className="text-right">
                    <Amount value={payment.amount} />
                  </TableCell>
                  <TableCell>{t(`Method_${payment.method}`)}</TableCell>
                  <TableCell className="max-w-56 truncate" title={payment.notes ?? ''}>
                    {payment.notes ?? ''}
                  </TableCell>
                  <TableCell>
                    {canOperate ? (
                      payment.bankTransactionId !== null ? (
                        <Button
                          variant="destructive"
                          size="sm"
                          disabled={pending}
                          onClick={() => {
                            setActionError(null)
                            setConfirm({ kind: 'undo', paymentId: payment.id })
                          }}
                        >
                          {t('Details_Action_UndoReconciliation')}
                        </Button>
                      ) : (
                        <Button
                          variant="destructive"
                          size="sm"
                          disabled={pending}
                          onClick={() => {
                            setActionError(null)
                            setConfirm({ kind: 'remove', paymentId: payment.id })
                          }}
                        >
                          {t('Action_RemovePayment')}
                        </Button>
                      )
                    ) : null}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </section>

      {charge.receipt || charge.status === 'Paid' ? (
        <section className="flex flex-col gap-3">
          <h2 className="text-lg font-semibold">{t('Receipt_Title')}</h2>
          {charge.receipt ? (
            <Card>
              <CardContent className="flex flex-col gap-3">
                <ReceiptSummaryLine receipt={charge.receipt} />
                <div className="flex flex-wrap gap-2">
                  <DownloadReceiptButton receipt={charge.receipt} />
                  {canOperate ? <AnnulReceiptButton receipt={charge.receipt} /> : null}
                </div>
              </CardContent>
            </Card>
          ) : (
            <p className="text-sm text-muted-foreground">{t('Receipt_None')}</p>
          )}
        </section>
      ) : null}

      {cancelled || !canOperate ? null : charge.payments.length > 0 ? (
        <section className="flex flex-col gap-3">
          <h2 className="text-lg font-semibold">{t('Details_Section_Cancel')}</h2>
          <p role="note" className="text-sm text-muted-foreground sm:max-w-md">
            {t('Details_Cancel_HasPayments')}
          </p>
        </section>
      ) : (
        <section className="flex flex-col gap-3">
          <h2 className="text-lg font-semibold">{t('Details_Section_Cancel')}</h2>
          <div className="flex flex-col gap-3 sm:max-w-md">
            <FormField
              id="cancel-reason"
              label={t('Field_CancelReason')}
              error={reasonError ?? undefined}
            >
              <Input
                id="cancel-reason"
                value={reason}
                maxLength={500}
                onChange={(event) => {
                  setReason(event.target.value)
                  setReasonError(null)
                }}
              />
            </FormField>
            <div>
              <Button
                variant="destructive"
                disabled={pending}
                onClick={() => {
                  setActionError(null)
                  setConfirm({ kind: 'cancel' })
                }}
              >
                {t('Action_CancelCharge')}
              </Button>
            </div>
          </div>
        </section>
      )}

      <div>
        <Button asChild variant="outline">
          <Link to="/fees/charges">{t('Action_Back')}</Link>
        </Button>
      </div>

      <ConfirmDialog
        open={confirm !== null}
        onOpenChange={(open) => {
          if (!open) {
            setConfirm(null)
          }
        }}
        title={dialog.title}
        description={dialog.description}
        confirmLabel={dialog.title}
        destructive
        pending={pending}
        error={actionError}
        onConfirm={() => void confirmAction()}
      />
    </div>
  )
}
