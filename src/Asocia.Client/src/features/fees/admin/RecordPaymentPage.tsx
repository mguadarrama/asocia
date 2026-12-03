import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, Navigate, useNavigate, useParams } from 'react-router'

import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Checkbox } from '@/components/ui/checkbox'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import {
  ActionError,
  Amount,
  EmptyState,
  ErrorState,
  FormField,
  NativeSelect,
  PageHeader,
  PageSkeleton,
} from '@/features/fees/admin/components'
import {
  FeesApiError,
  usePaymentForm,
  useRecordPayment,
  type FeeChargePaymentFormResponse,
  type FeePaymentRequest,
  type PaymentMethod,
} from '@/features/fees/admin/api'
import { firstFieldCodes, type FieldErrors } from '@/features/fees/admin/fields'
import { formatAmountInput, formatConcept, parseAmount } from '@/features/fees/admin/format'
import { formatMoney } from '@/features/fees/format'
import { errorCode } from '@/features/fees/useMyFees'

const METHODS: PaymentMethod[] = ['Cash', 'Card', 'BankTransfer', 'Other']

export function RecordPaymentPage() {
  const { t } = useTranslation(['fees', 'common'])
  const params = useParams()
  const id = params.id && /^\d+$/.test(params.id) ? Number(params.id) : null
  const query = usePaymentForm(id)

  const header = <PageHeader title={t('RecordPayment_Title')} />

  if (id === null) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <EmptyState title={t('errors.fees.charge_not_found', { ns: 'common' })} />
      </div>
    )
  }

  if (query.isPending) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <PageSkeleton rows={1} />
      </div>
    )
  }

  if (query.isError || !query.data) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <ErrorState
          error={query.error}
          onRetry={() => void query.refetch()}
          retrying={query.isFetching}
        />
      </div>
    )
  }

  if (query.data.charge.status === 'Cancelled') {
    return <Navigate to={`/fees/charges/${id}`} replace />
  }

  return (
    <div className="flex flex-col gap-6">
      {header}
      <PaymentForm form={query.data} />
    </div>
  )
}

function PaymentForm({ form }: { form: FeeChargePaymentFormResponse }) {
  const { t, i18n } = useTranslation(['fees', 'common'])
  const navigate = useNavigate()
  const recordPayment = useRecordPayment(form.charge.id)

  const [amount, setAmount] = useState(
    form.suggestedAmount !== null ? formatAmountInput(form.suggestedAmount) : '',
  )
  const [paidOn, setPaidOn] = useState(form.today)
  const [method, setMethod] = useState<PaymentMethod>('Cash')
  const [notes, setNotes] = useState('')
  const [allowOverpayment, setAllowOverpayment] = useState(false)

  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState<string | null>(null)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setFormError(null)

    const errors: FieldErrors = {}
    const amountValue = parseAmount(amount)
    if (amount.trim().length === 0) {
      errors.amount = 'required'
    } else if (amountValue === null) {
      errors.amount = 'amount_invalid'
    } else if (amountValue <= 0) {
      errors.amount = 'positive'
    }

    if (!paidOn) {
      errors.paidOn = 'required'
    }

    if (notes.trim().length > 500) {
      errors.notes = 'max_length'
    }

    setFieldErrors(errors)
    if (Object.keys(errors).length > 0 || amountValue === null) {
      return
    }

    const request: FeePaymentRequest = {
      amount: amountValue,
      paidOn,
      method,
      notes: notes.trim().length > 0 ? notes.trim() : null,
      allowOverpayment,
    }

    try {
      await recordPayment.mutateAsync(request)
      navigate(`/fees/charges/${form.charge.id}`)
    } catch (error) {
      if (error instanceof FeesApiError && Object.keys(error.fields).length > 0) {
        setFieldErrors(firstFieldCodes(error.fields))
      } else {
        setFormError(errorCode(error))
      }
    }
  }

  const charge = form.charge

  return (
    <div className="flex flex-col gap-4">
      <Card>
        <CardContent>
          <dl className="grid gap-x-6 gap-y-2 text-sm sm:grid-cols-2">
            <div className="flex flex-col">
              <dt className="text-muted-foreground">{t('Charges_Column_Member')}</dt>
              <dd>
                {charge.memberName}
                {charge.memberNumber !== null ? ` (${charge.memberNumber})` : ''}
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
          </dl>
          <p className="mt-3 text-sm text-muted-foreground">
            {t('RecordPayment_Pending', {
              p0: formatMoney(charge.pending, i18n.language),
            })}
          </p>
        </CardContent>
      </Card>

      <form onSubmit={(event) => void submit(event)} className="flex flex-col gap-4" noValidate>
        <ActionError code={formError} />

        <Card>
          <CardContent className="grid gap-4 sm:grid-cols-2">
            <FormField
              id="payment-amount"
              label={t('Field_ChargeAmount')}
              hint={t('Field_Amount_Hint')}
              error={fieldErrors.amount}
            >
              <Input
                id="payment-amount"
                value={amount}
                onChange={(event) => setAmount(event.target.value)}
                inputMode="decimal"
              />
            </FormField>

            <FormField id="payment-paid-on" label={t('Field_PaidOn')} error={fieldErrors.paidOn}>
              <Input
                id="payment-paid-on"
                type="date"
                value={paidOn}
                onChange={(event) => setPaidOn(event.target.value)}
              />
            </FormField>

            <FormField id="payment-method" label={t('Field_Method')} error={fieldErrors.method}>
              <NativeSelect
                id="payment-method"
                value={method}
                onChange={(event) => setMethod(event.target.value as PaymentMethod)}
              >
                {METHODS.map((value) => (
                  <option key={value} value={value}>
                    {t(`Method_${value}`)}
                  </option>
                ))}
              </NativeSelect>
            </FormField>

            <FormField id="payment-notes" label={t('Field_Notes')} error={fieldErrors.notes}>
              <Input
                id="payment-notes"
                value={notes}
                maxLength={500}
                onChange={(event) => setNotes(event.target.value)}
              />
            </FormField>

            <div className="flex items-center gap-2 sm:col-span-2">
              <Checkbox
                id="payment-allow-overpayment"
                checked={allowOverpayment}
                onCheckedChange={(checked) => setAllowOverpayment(checked === true)}
              />
              <Label htmlFor="payment-allow-overpayment">{t('Field_AllowOverpayment')}</Label>
            </div>
          </CardContent>
        </Card>

        <div className="flex flex-wrap gap-2">
          <Button type="submit" disabled={recordPayment.isPending}>
            {t('Action_Save')}
          </Button>
          <Button asChild variant="outline">
            <Link to={`/fees/charges/${charge.id}`}>{t('Action_Back')}</Link>
          </Button>
        </div>
      </form>
    </div>
  )
}
