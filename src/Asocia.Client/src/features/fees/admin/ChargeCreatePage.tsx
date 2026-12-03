import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useNavigate } from 'react-router'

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
} from '@/features/fees/admin/components'
import {
  FeesApiError,
  useChargeCreateForm,
  useCreateFeeCharge,
  type FeeChargeCreateRequest,
} from '@/features/fees/admin/api'
import { firstFieldCodes, type FieldErrors } from '@/features/fees/admin/fields'
import { parseAmount, todayIso } from '@/features/fees/admin/format'
import { errorCode } from '@/features/fees/useMyFees'

export function ChargeCreatePage() {
  const { t } = useTranslation(['fees', 'common'])
  const navigate = useNavigate()
  const form = useChargeCreateForm()
  const createCharge = useCreateFeeCharge()

  const [memberId, setMemberId] = useState('')
  const [feeTypeId, setFeeTypeId] = useState('')
  const [amount, setAmount] = useState('')
  const [dueDate, setDueDate] = useState(todayIso())
  const [concept, setConcept] = useState('')

  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState<string | null>(null)

  const header = <PageHeader title={t('Charges_Create_Title')} />

  if (form.isPending) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <PageSkeleton rows={1} />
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

  const { members, feeTypes } = form.data

  if (members.length === 0 || feeTypes.length === 0) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <EmptyState title={t('Charges_Create_Empty')}>
          <Button asChild variant="outline">
            <Link to="/fees/charges">{t('Action_Back')}</Link>
          </Button>
        </EmptyState>
      </div>
    )
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setFormError(null)

    const errors: FieldErrors = {}
    if (!memberId) {
      errors.memberId = 'required'
    }
    if (!feeTypeId) {
      errors.feeTypeId = 'required'
    }

    const amountValue = parseAmount(amount)
    if (amount.trim().length === 0) {
      errors.amount = 'required'
    } else if (amountValue === null) {
      errors.amount = 'amount_invalid'
    } else if (amountValue <= 0) {
      errors.amount = 'positive'
    }

    if (!dueDate) {
      errors.dueDate = 'required'
    }

    const trimmedConcept = concept.trim()
    if (trimmedConcept.length === 0) {
      errors.concept = 'required'
    } else if (trimmedConcept.length > 200) {
      errors.concept = 'max_length'
    }

    setFieldErrors(errors)
    if (Object.keys(errors).length > 0 || amountValue === null) {
      return
    }

    const request: FeeChargeCreateRequest = {
      memberId: Number(memberId),
      feeTypeId: Number(feeTypeId),
      amount: amountValue,
      dueDate,
      concept: trimmedConcept,
    }

    try {
      const id = await createCharge.mutateAsync(request)
      navigate(`/fees/charges/${id}`)
    } catch (error) {
      if (error instanceof FeesApiError && Object.keys(error.fields).length > 0) {
        setFieldErrors(firstFieldCodes(error.fields))
      } else {
        setFormError(errorCode(error))
      }
    }
  }

  return (
    <div className="flex flex-col gap-6">
      {header}
      <form onSubmit={(event) => void submit(event)} className="flex flex-col gap-4" noValidate>
        <ActionError code={formError} />
        <Card>
          <CardContent className="grid gap-4 sm:grid-cols-2">
            <FormField id="charge-member" label={t('Field_Member')} error={fieldErrors.memberId}>
              <NativeSelect
                id="charge-member"
                value={memberId}
                onChange={(event) => setMemberId(event.target.value)}
              >
                <option value="">{t('Val_SelectMember')}</option>
                {members.map((member) => (
                  <option key={member.id} value={String(member.id)}>
                    {member.memberNumber !== null
                      ? `${member.memberNumber} – ${member.fullName}`
                      : member.fullName}
                  </option>
                ))}
              </NativeSelect>
            </FormField>

            <FormField id="charge-type" label={t('Field_FeeType')} error={fieldErrors.feeTypeId}>
              <NativeSelect
                id="charge-type"
                value={feeTypeId}
                onChange={(event) => setFeeTypeId(event.target.value)}
              >
                <option value="">{t('Val_SelectType')}</option>
                {feeTypes.map((feeType) => (
                  <option key={feeType.id} value={String(feeType.id)}>
                    {feeType.name}
                  </option>
                ))}
              </NativeSelect>
            </FormField>

            <FormField
              id="charge-amount"
              label={t('Field_ChargeAmount')}
              hint={t('Field_Amount_Hint')}
              error={fieldErrors.amount}
            >
              <Input
                id="charge-amount"
                value={amount}
                onChange={(event) => setAmount(event.target.value)}
                inputMode="decimal"
              />
            </FormField>

            <FormField id="charge-due-date" label={t('Field_DueDate')} error={fieldErrors.dueDate}>
              <Input
                id="charge-due-date"
                type="date"
                value={dueDate}
                onChange={(event) => setDueDate(event.target.value)}
              />
            </FormField>

            <div className="sm:col-span-2">
              <FormField
                id="charge-concept"
                label={t('Field_Concept')}
                error={fieldErrors.concept}
              >
                <Input
                  id="charge-concept"
                  value={concept}
                  onChange={(event) => setConcept(event.target.value)}
                  maxLength={200}
                />
              </FormField>
            </div>
          </CardContent>
        </Card>

        <div className="flex flex-wrap gap-2">
          <Button type="submit" disabled={createCharge.isPending}>
            {t('Action_Save')}
          </Button>
          <Button asChild variant="outline">
            <Link to="/fees/charges">{t('Action_Back')}</Link>
          </Button>
        </div>
      </form>
    </div>
  )
}
