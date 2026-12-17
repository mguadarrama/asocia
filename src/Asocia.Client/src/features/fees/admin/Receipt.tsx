import { useState } from 'react'
import { useTranslation } from 'react-i18next'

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
import { Input } from '@/components/ui/input'
import { useAnnulReceipt, type ReceiptSummaryResponse } from '@/features/fees/admin/api'
import { ActionError, FormField } from '@/features/fees/admin/components'
import { formatInstant } from '@/features/fees/admin/format'
import { errorCode } from '@/features/fees/useMyFees'

/** Enlace directo al PDF: el servidor responde con attachment. */
export function receiptPdfUrl(receiptId: number): string {
  return `/api/v1/receipts/${receiptId}/pdf`
}

export function DownloadReceiptButton({ receipt }: { receipt: ReceiptSummaryResponse }) {
  const { t } = useTranslation('fees')

  return (
    <Button asChild variant="outline" size="sm">
      <a href={receiptPdfUrl(receipt.id)} download>
        {t('Receipt_Download')}
      </a>
    </Button>
  )
}

export function ReceiptStatusBadge({ receipt }: { receipt: ReceiptSummaryResponse }) {
  const { t } = useTranslation('fees')
  const issued = receipt.status === 'Issued'

  return (
    <Badge variant={issued ? 'secondary' : 'outline'}>
      {receipt.number} · {t(issued ? 'Receipt_Status_Issued' : 'Receipt_Status_Cancelled')}
    </Badge>
  )
}

/** Motivo enseñable de una anulación: el código automático se traduce. */
export function receiptCancelReasonText(
  receipt: ReceiptSummaryResponse,
  t: (key: string) => string,
): string {
  if (receipt.cancelReason === 'payment_removed') {
    return t('Receipt_Cancelled_PaymentRemoved')
  }
  return receipt.cancelReason ?? ''
}

export function AnnulReceiptButton({ receipt }: { receipt: ReceiptSummaryResponse }) {
  const { t } = useTranslation(['fees', 'common'])
  const annul = useAnnulReceipt(receipt.id)
  const [open, setOpen] = useState(false)
  const [reason, setReason] = useState('')
  const [reasonError, setReasonError] = useState<string | undefined>(undefined)
  const [actionError, setActionError] = useState<string | null>(null)

  if (receipt.status !== 'Issued') {
    return null
  }

  async function confirm() {
    const trimmed = reason.trim()
    if (trimmed.length === 0) {
      setReasonError('required')
      return
    }
    if (trimmed.length > 500) {
      setReasonError('max_length')
      return
    }
    setReasonError(undefined)
    setActionError(null)
    try {
      await annul.mutateAsync(trimmed)
      setOpen(false)
      setReason('')
    } catch (error) {
      setActionError(errorCode(error))
    }
  }

  return (
    <>
      <Button
        variant="destructive"
        size="sm"
        disabled={annul.isPending}
        onClick={() => setOpen(true)}
      >
        {t('Receipt_Annul')}
      </Button>
      <Dialog
        open={open}
        onOpenChange={(next) => {
          setOpen(next)
          if (!next) {
            setReasonError(undefined)
            setActionError(null)
          }
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t('Receipt_Annul')}</DialogTitle>
            <DialogDescription>{t('Receipt_Annul_Confirm')}</DialogDescription>
          </DialogHeader>
          <FormField id={`receipt-cancel-reason-${receipt.id}`} label={t('Field_CancelReason')} error={reasonError}>
            <Input
              id={`receipt-cancel-reason-${receipt.id}`}
              value={reason}
              maxLength={500}
              onChange={(event) => {
                setReason(event.target.value)
                setReasonError(undefined)
              }}
            />
          </FormField>
          <ActionError code={actionError ?? (annul.isError ? errorCode(annul.error) : null)} />
          <DialogFooter>
            <Button
              variant="outline"
              onClick={() => setOpen(false)}
              disabled={annul.isPending}
            >
              {t('common:Ui_Cancel')}
            </Button>
            <Button
              variant="destructive"
              onClick={() => void confirm()}
              disabled={annul.isPending}
            >
              {t('Receipt_Annul')}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  )
}

/** Línea de estado para celdas y tarjetas: número, estado y fechas. */
export function ReceiptSummaryLine({ receipt }: { receipt: ReceiptSummaryResponse }) {
  const { t, i18n } = useTranslation('fees')

  return (
    <span className="flex flex-col gap-1">
      <ReceiptStatusBadge receipt={receipt} />
      <span className="text-sm text-muted-foreground">
        {t('Receipt_Issued_Label', {
          p0: formatInstant(receipt.issuedAtUtc, i18n.language),
        })}
        {receipt.status === 'Cancelled' && receipt.cancelledAtUtc
          ? ` · ${t('Receipt_Cancelled_Detail', {
              p0: formatInstant(receipt.cancelledAtUtc, i18n.language),
              p1: receiptCancelReasonText(receipt, (key) => t(key)),
            })}`
          : null}
      </span>
    </span>
  )
}
