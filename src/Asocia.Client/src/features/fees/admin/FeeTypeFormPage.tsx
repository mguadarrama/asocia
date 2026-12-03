import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useNavigate, useParams } from 'react-router'

import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import {
  ActionError,
  EmptyState,
  ErrorState,
  FormField,
  NativeSelect,
  PageHeader,
  PageSkeleton,
  TextArea,
} from '@/features/fees/admin/components'
import {
  FeesApiError,
  useCreateFeeType,
  useFeeType,
  useUpdateFeeType,
  type FeeKind,
  type FeePeriod,
  type FeeTypeRequest,
  type FeeTypeResponse,
} from '@/features/fees/admin/api'
import { firstFieldCodes, type FieldErrors } from '@/features/fees/admin/fields'
import { formatAmountInput, parseAmount } from '@/features/fees/admin/format'
import { errorCode } from '@/features/fees/useMyFees'

const KINDS: FeeKind[] = ['Periodic', 'Entry', 'Extraordinary']
const PERIODS: FeePeriod[] = ['Annual', 'Semiannual', 'Quarterly', 'Monthly']

export function FeeTypeFormPage() {
  const { t } = useTranslation(['fees', 'common'])
  const params = useParams()
  const id = params.id && /^\d+$/.test(params.id) ? Number(params.id) : null
  const isEdit = params.id !== undefined
  const query = useFeeType(isEdit ? id : null)

  const header = (
    <PageHeader title={isEdit ? t('Edit_Title') : t('Create_Title')} description={t('Fees_Types_Description')} />
  )

  if (isEdit && id === null) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <EmptyState title={t('errors.fees.type_not_found', { ns: 'common' })} />
      </div>
    )
  }

  if (isEdit && query.isPending) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <PageSkeleton rows={1} />
      </div>
    )
  }

  if (isEdit && (query.isError || !query.data)) {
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

  return (
    <div className="flex flex-col gap-6">
      {header}
      <FeeTypeForm id={id} initial={query.data ?? null} />
    </div>
  )
}

function FeeTypeForm({ id, initial }: { id: number | null; initial: FeeTypeResponse | null }) {
  const { t } = useTranslation(['fees', 'common'])
  const navigate = useNavigate()
  const createType = useCreateFeeType()
  const updateType = useUpdateFeeType(id ?? 0)

  const [name, setName] = useState(initial?.name ?? '')
  const [kind, setKind] = useState<FeeKind>(initial?.kind ?? 'Periodic')
  const [period, setPeriod] = useState<FeePeriod>(initial?.period ?? 'Annual')
  const [amount, setAmount] = useState(
    initial ? formatAmountInput(initial.defaultAmount) : '',
  )
  const [description, setDescription] = useState(initial?.description ?? '')
  const [dueDay, setDueDay] = useState(
    initial ? String(initial.dueDay) : '10',
  )
  const [earlyPaymentDays, setEarlyPaymentDays] = useState(
    initial ? String(initial.earlyPaymentDays) : '5',
  )

  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState<string | null>(null)

  const monthly = kind === 'Periodic' && period === 'Monthly'
  const pending = createType.isPending || updateType.isPending

  function changeKind(next: FeeKind) {
    setKind(next)
    if (next !== 'Periodic') {
      setPeriod('None')
    } else if (period === 'None') {
      setPeriod('Annual')
    }
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setFormError(null)

    const errors: FieldErrors = {}
    const trimmedName = name.trim()
    if (trimmedName.length === 0) {
      errors.name = 'required'
    } else if (trimmedName.length > 200) {
      errors.name = 'max_length'
    }

    const amountValue = parseAmount(amount)
    if (amount.trim().length === 0) {
      errors.defaultAmount = 'required'
    } else if (amountValue === null) {
      errors.defaultAmount = 'amount_invalid'
    } else if (amountValue <= 0) {
      errors.defaultAmount = 'positive'
    }

    const dueDayValue = Number.parseInt(dueDay, 10)
    const earlyPaymentValue = Number.parseInt(earlyPaymentDays, 10)
    if (monthly) {
      if (!Number.isInteger(dueDayValue) || dueDay.length === 0) {
        errors.dueDay = 'required'
      } else if (dueDayValue < 1 || dueDayValue > 28) {
        errors.dueDay = 'due_day_range'
      }

      if (!Number.isInteger(earlyPaymentValue) || earlyPaymentDays.length === 0) {
        errors.earlyPaymentDays = 'required'
      } else if (earlyPaymentValue < 0 || earlyPaymentValue > 15) {
        errors.earlyPaymentDays = 'early_payment_days_range'
      }
    }

    setFieldErrors(errors)
    if (Object.keys(errors).length > 0 || amountValue === null) {
      return
    }

    const request: FeeTypeRequest = {
      name: trimmedName,
      kind,
      period: kind === 'Periodic' ? period : 'None',
      defaultAmount: amountValue,
      description: description.trim().length > 0 ? description.trim() : null,
      dueDay: Number.isInteger(dueDayValue) ? dueDayValue : 10,
      earlyPaymentDays: Number.isInteger(earlyPaymentValue) ? earlyPaymentValue : 0,
    }

    try {
      if (id === null) {
        await createType.mutateAsync(request)
      } else {
        await updateType.mutateAsync(request)
      }
      navigate('/fees/types')
    } catch (error) {
      if (error instanceof FeesApiError && Object.keys(error.fields).length > 0) {
        setFieldErrors(firstFieldCodes(error.fields))
      } else {
        setFormError(errorCode(error))
      }
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="flex flex-col gap-4" noValidate>
      <ActionError code={formError} />
      <Card>
        <CardContent className="grid gap-4 sm:grid-cols-2">
          <FormField id="fee-type-name" label={t('Field_Name')} error={fieldErrors.name}>
            <Input
              id="fee-type-name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              maxLength={200}
              autoComplete="off"
            />
          </FormField>

          <FormField id="fee-type-kind" label={t('Field_Kind')} error={fieldErrors.kind}>
            <NativeSelect
              id="fee-type-kind"
              value={kind}
              onChange={(event) => changeKind(event.target.value as FeeKind)}
            >
              {KINDS.map((value) => (
                <option key={value} value={value}>
                  {t(`Kind_${value}`)}
                </option>
              ))}
            </NativeSelect>
          </FormField>

          {kind === 'Periodic' ? (
            <FormField id="fee-type-period" label={t('Field_Period')} error={fieldErrors.period}>
              <NativeSelect
                id="fee-type-period"
                value={period}
                onChange={(event) => setPeriod(event.target.value as FeePeriod)}
              >
                {PERIODS.map((value) => (
                  <option key={value} value={value}>
                    {t(`Period_${value}`)}
                  </option>
                ))}
              </NativeSelect>
            </FormField>
          ) : null}

          <FormField
            id="fee-type-amount"
            label={t('Field_Amount')}
            hint={t('Field_Amount_Hint')}
            error={fieldErrors.defaultAmount}
          >
            <Input
              id="fee-type-amount"
              value={amount}
              onChange={(event) => setAmount(event.target.value)}
              inputMode="decimal"
            />
          </FormField>

          <div className="sm:col-span-2">
            <FormField
              id="fee-type-description"
              label={t('Field_Description')}
              error={fieldErrors.description}
            >
              <TextArea
                id="fee-type-description"
                value={description}
                onChange={(event) => setDescription(event.target.value)}
                maxLength={1000}
                rows={3}
              />
            </FormField>
          </div>

          {monthly ? (
            <>
              <FormField
                id="fee-type-due-day"
                label={t('Field_DueDay')}
                hint={t('Help_DueDay')}
                error={fieldErrors.dueDay}
              >
                <Input
                  id="fee-type-due-day"
                  type="number"
                  min={1}
                  max={28}
                  value={dueDay}
                  onChange={(event) => setDueDay(event.target.value)}
                />
              </FormField>
              <FormField
                id="fee-type-early-payment"
                label={t('Field_EarlyPaymentDays')}
                hint={t('Help_EarlyPaymentDays')}
                error={fieldErrors.earlyPaymentDays}
              >
                <Input
                  id="fee-type-early-payment"
                  type="number"
                  min={0}
                  max={15}
                  value={earlyPaymentDays}
                  onChange={(event) => setEarlyPaymentDays(event.target.value)}
                />
              </FormField>
            </>
          ) : null}
        </CardContent>
      </Card>

      <div className="flex flex-wrap gap-2">
        <Button type="submit" disabled={pending}>
          {t('Action_Save')}
        </Button>
        <Button asChild variant="outline">
          <Link to="/fees/types">{t('Action_Back')}</Link>
        </Button>
      </div>
    </form>
  )
}
