import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useSearchParams } from 'react-router'

import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import {
  ActionError,
  EmptyState,
  ErrorState,
  FormField,
  NativeSelect,
  Notice,
  PageHeader,
  PageSkeleton,
} from '@/features/fees/admin/components'
import {
  FeesApiError,
  useGenerateFeeCharges,
  useGenerateForm,
  type FeeChargeGenerateRequest,
} from '@/features/fees/admin/api'
import { firstFieldCodes, type FieldErrors } from '@/features/fees/admin/fields'
import { formatAmountInput, parseAmount } from '@/features/fees/admin/format'
import { numberParam } from '@/features/fees/admin/params'
import { formatDate } from '@/features/fees/format'
import { errorCode } from '@/features/fees/useMyFees'

export function ChargeGeneratePage() {
  const { t, i18n } = useTranslation(['fees', 'common'])
  const [searchParams, setSearchParams] = useSearchParams()

  const feeTypeId = numberParam(searchParams.get('feeTypeId')) ?? null
  const year = numberParam(searchParams.get('year')) ?? null
  const periodStart = searchParams.get('periodStart')

  const form = useGenerateForm({ feeTypeId, year, periodStart })

  const [typeDraft, setTypeDraft] = useState(feeTypeId ? String(feeTypeId) : '')
  const [yearDraft, setYearDraft] = useState<string | null>(year ? String(year) : null)

  const header = <PageHeader title={t('Generate_Title')} />

  function showPeriods(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const next = new URLSearchParams()
    if (typeDraft) {
      next.set('feeTypeId', typeDraft)
    }
    if (yearDraft) {
      next.set('year', yearDraft)
    }
    setSearchParams(next)
  }

  function selectRange(start: string) {
    const next = new URLSearchParams()
    if (form.data?.selectedType) {
      next.set('feeTypeId', String(form.data.selectedType.id))
    }
    next.set('year', String(form.data?.year ?? year ?? ''))
    next.set('periodStart', start)
    setSearchParams(next)
  }

  if (form.isPending) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <PageSkeleton rows={2} />
      </div>
    )
  }

  if (form.isError || !form.data) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <ErrorState
          error={form.error}
          onRetry={() => void form.refetch()}
          retrying={form.isFetching}
        />
      </div>
    )
  }

  const data = form.data
  const currentYear = yearDraft ?? String(data.year || data.currentYear)

  return (
    <div className="flex flex-col gap-6">
      {header}

      <section className="flex flex-col gap-3">
        <h2 className="text-lg font-semibold">{t('Generate_Step1')}</h2>
        <form onSubmit={showPeriods} className="flex flex-col gap-3 sm:flex-row sm:items-end">
          <div className="flex min-w-0 flex-1 flex-col gap-1.5">
            <FormField id="generate-type" label={t('Field_FeeType')}>
              <NativeSelect
                id="generate-type"
                value={typeDraft}
                onChange={(event) => setTypeDraft(event.target.value)}
              >
                <option value="">{t('Val_SelectType')}</option>
                {data.feeTypes.map((feeType) => (
                  <option key={feeType.id} value={String(feeType.id)}>
                    {feeType.name}
                  </option>
                ))}
              </NativeSelect>
            </FormField>
          </div>
          <div className="flex w-full flex-col gap-1.5 sm:w-40">
            <FormField id="generate-year" label={t('Field_Year')}>
              <Input
                id="generate-year"
                type="number"
                min={2000}
                max={2100}
                value={currentYear}
                onChange={(event) => setYearDraft(event.target.value)}
              />
            </FormField>
          </div>
          <Button type="submit">{t('Generate_ShowPeriods')}</Button>
        </form>
      </section>

      {data.feeTypes.length === 0 ? (
        <EmptyState title={t('Generate_NoTypes')} />
      ) : data.selectedType === null ? null : (
        <section className="flex flex-col gap-3">
          <h2 className="text-lg font-semibold">{t('Generate_Step2')}</h2>

          {data.periodRanges.length === 0 ? (
            <EmptyState title={t('Generate_NoPeriods')} />
          ) : (
            <ul className="flex flex-wrap gap-2">
              {data.periodRanges.map((range) => {
                const selected = data.selectedRange?.start === range.start
                return (
                  <li key={range.start}>
                    <Button
                      type="button"
                      variant={selected ? 'default' : 'outline'}
                      size="sm"
                      onClick={() => selectRange(range.start)}
                    >
                      {formatDate(range.start, i18n.language)} –{' '}
                      {formatDate(range.end, i18n.language)}
                    </Button>
                  </li>
                )
              })}
            </ul>
          )}

          {data.hasPreview && data.selectedRange !== null ? (
            <GenerateForm
              key={data.selectedRange.start}
              feeTypeId={data.selectedType.id}
              periodStart={data.selectedRange.start}
              toCreate={data.toCreate}
              alreadyExisted={data.alreadyExisted}
              suggestedAmount={data.suggestedAmount}
              suggestedConcept={data.suggestedConcept}
              suggestedDueDate={data.suggestedDueDate}
            />
          ) : null}
        </section>
      )}

      <div>
        <Button asChild variant="outline">
          <Link to="/fees/charges">{t('Action_Back')}</Link>
        </Button>
      </div>
    </div>
  )
}

function GenerateForm({
  feeTypeId,
  periodStart,
  toCreate,
  alreadyExisted,
  suggestedAmount,
  suggestedConcept,
  suggestedDueDate,
}: {
  feeTypeId: number
  periodStart: string
  toCreate: number
  alreadyExisted: number
  suggestedAmount: number | null
  suggestedConcept: string | null
  suggestedDueDate: string | null
}) {
  const { t } = useTranslation(['fees', 'common'])
  const generate = useGenerateFeeCharges()

  const [amount, setAmount] = useState(
    suggestedAmount !== null ? formatAmountInput(suggestedAmount) : '',
  )
  const [concept, setConcept] = useState(suggestedConcept ?? '')
  const [dueDate, setDueDate] = useState(suggestedDueDate ?? '')

  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setFormError(null)
    setNotice(null)

    const errors: FieldErrors = {}
    const amountValue = parseAmount(amount)
    if (amount.trim().length === 0) {
      errors.amount = 'required'
    } else if (amountValue === null) {
      errors.amount = 'amount_invalid'
    } else if (amountValue <= 0) {
      errors.amount = 'positive'
    }

    const trimmedConcept = concept.trim()
    if (trimmedConcept.length === 0) {
      errors.concept = 'required'
    } else if (trimmedConcept.length > 200) {
      errors.concept = 'max_length'
    }

    if (!dueDate) {
      errors.dueDate = 'required'
    }

    setFieldErrors(errors)
    if (Object.keys(errors).length > 0 || amountValue === null) {
      return
    }

    const request: FeeChargeGenerateRequest = {
      feeTypeId,
      periodStart,
      amount: amountValue,
      dueDate,
      concept: trimmedConcept,
    }

    try {
      const result = await generate.mutateAsync(request)
      setNotice(t('Generate_Done', { p0: result.created, p1: result.alreadyExisted }))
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
      <p className="text-sm text-muted-foreground">
        {t('Generate_Preview', { p0: toCreate, p1: alreadyExisted })}
      </p>

      <ActionError code={formError} />
      {notice ? (
        <Notice>
          {notice}{' '}
          <Link
            to={`/fees/charges?feeTypeId=${feeTypeId}&year=${periodStart.slice(0, 4)}`}
            className="underline underline-offset-4"
          >
            {t('Charges_Index_Title')}
          </Link>
        </Notice>
      ) : null}

      <Card>
        <CardContent className="grid gap-4 sm:grid-cols-2">
          <FormField
            id="generate-amount"
            label={t('Field_ChargeAmount')}
            hint={t('Field_Amount_Hint')}
            error={fieldErrors.amount}
          >
            <Input
              id="generate-amount"
              value={amount}
              onChange={(event) => setAmount(event.target.value)}
              inputMode="decimal"
            />
          </FormField>

          <FormField id="generate-due-date" label={t('Field_DueDate')} error={fieldErrors.dueDate}>
            <Input
              id="generate-due-date"
              type="date"
              value={dueDate}
              onChange={(event) => setDueDate(event.target.value)}
            />
          </FormField>

          <div className="sm:col-span-2">
            <FormField
              id="generate-concept"
              label={t('Field_Concept')}
              error={fieldErrors.concept}
            >
              <Input
                id="generate-concept"
                value={concept}
                onChange={(event) => setConcept(event.target.value)}
                maxLength={200}
              />
            </FormField>
          </div>
        </CardContent>
      </Card>

      <div>
        <Button type="submit" disabled={generate.isPending}>
          {t('Generate_Submit')}
        </Button>
      </div>
    </form>
  )
}
