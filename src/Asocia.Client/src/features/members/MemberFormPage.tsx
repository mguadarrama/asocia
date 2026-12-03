import { useEffect, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useNavigate, useParams } from 'react-router'

import { translateFieldError } from '@/api/errors'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Label } from '@/components/ui/label'
import { MemberDetailsSkeleton, MembersError, SelectField, TextField } from '@/features/members/MembersUi'
import { useCreateForm, useCreateMember, useEditForm, useUpdateMember } from '@/features/members/api'
import {
  fieldErrors,
  firstFieldError,
  otherFieldErrors,
  useMemberErrorMessage,
} from '@/features/members/errors'
import { formatAmountInput, parseAmountInput } from '@/features/members/format'
import type { MemberInput } from '@/features/members/types'

type MemberFormValues = {
  memberNumber: string
  firstName: string
  lastName: string
  email: string
  phone: string
  nationalId: string
  alias: string
  coHolderName: string
  joinedOn: string
  recurringFeeTypeId: string
  recurringFeeAmount: string
  sendInvitation: boolean
}

const EMPTY_VALUES: MemberFormValues = {
  memberNumber: '',
  firstName: '',
  lastName: '',
  email: '',
  phone: '',
  nationalId: '',
  alias: '',
  coHolderName: '',
  joinedOn: '',
  recurringFeeTypeId: '',
  recurringFeeAmount: '',
  sendInvitation: true,
}

const KNOWN_FIELDS = [
  'memberNumber',
  'firstName',
  'lastName',
  'email',
  'phone',
  'nationalId',
  'alias',
  'coHolderName',
  'joinedOn',
  'recurringFeeTypeId',
  'recurringFeeAmount',
]

export function MemberFormPage({ mode }: { mode: 'create' | 'edit' }) {
  const { t } = useTranslation('members')
  const { id: idParam } = useParams()
  const navigate = useNavigate()
  const id = Number(idParam)
  const isEdit = mode === 'edit'

  const createForm = useCreateForm(!isEdit)
  const editForm = useEditForm(id, isEdit)
  const createMember = useCreateMember()
  const updateMember = useUpdateMember(id)
  const errorMessage = useMemberErrorMessage()

  const [values, setValues] = useState<MemberFormValues>(EMPTY_VALUES)
  const [initialized, setInitialized] = useState(false)
  const [amountError, setAmountError] = useState<string | undefined>()

  const createData = createForm.data
  const editData = editForm.data
  const formError = isEdit ? editForm.error : createForm.error
  const isFormLoading = isEdit ? editForm.isPending : createForm.isPending
  const mutationError = isEdit ? updateMember.error : createMember.error
  const isSaving = isEdit ? updateMember.isPending : createMember.isPending
  const feeTypes = createData?.monthlyFeeTypes ?? editData?.monthlyFeeTypes ?? []
  const canEditEmail = editData?.canEditEmail ?? true
  const memberName = editData?.member.fullName ?? ''

  useEffect(() => {
    if (initialized) {
      return
    }

    if (!isEdit && createData) {
      setValues({
        ...EMPTY_VALUES,
        memberNumber: String(createData.nextMemberNumber),
        joinedOn: createData.today,
        sendInvitation: true,
      })
      setInitialized(true)
    }

    if (isEdit && editData) {
      const member = editData.member
      setValues({
        memberNumber: member.memberNumber ? String(member.memberNumber) : '',
        firstName: member.firstName,
        lastName: member.lastName,
        email: member.email ?? '',
        phone: member.phone ?? '',
        nationalId: member.nationalId ?? '',
        alias: member.alias ?? '',
        coHolderName: member.coHolderName ?? '',
        joinedOn: member.joinedOn,
        recurringFeeTypeId: member.recurringFeeTypeId
          ? String(member.recurringFeeTypeId)
          : '',
        recurringFeeAmount:
          member.recurringFeeAmount !== null
            ? formatAmountInput(member.recurringFeeAmount)
            : '',
        sendInvitation: false,
      })
      setInitialized(true)
    }
  }, [createData, editData, initialized, isEdit])

  if (isEdit && (!Number.isInteger(id) || id <= 0)) {
    return (
      <div className="flex flex-col gap-6">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Title_Edit')}</h1>
        <p>{t('errors.members.not_found', { ns: 'common' })}</p>
      </div>
    )
  }

  function update<K extends keyof MemberFormValues>(field: K, value: MemberFormValues[K]) {
    setValues((current) => ({ ...current, [field]: value }))
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setAmountError(undefined)

    const amount = parseAmountInput(values.recurringFeeAmount)
    if (amount === undefined) {
      setAmountError(t('Val_RecurringFeeAmountInvalid'))
      return
    }

    const input: MemberInput = {
      memberNumber: Number.parseInt(values.memberNumber, 10) || 0,
      firstName: values.firstName.trim() || null,
      lastName: values.lastName.trim() || null,
      email: values.email.trim() || null,
      phone: values.phone.trim() || null,
      nationalId: values.nationalId.trim() || null,
      alias: values.alias.trim() || null,
      coHolderName: values.coHolderName.trim() || null,
      joinedOn: values.joinedOn,
      recurringFeeTypeId: values.recurringFeeTypeId
        ? Number.parseInt(values.recurringFeeTypeId, 10)
        : null,
      recurringFeeAmount: amount,
      sendInvitation: values.sendInvitation,
    }

    if (isEdit) {
      updateMember.mutate(input, {
        onSuccess: () => navigate(`/members/${id}`),
      })
    } else {
      createMember.mutate(input, {
        onSuccess: (member) => navigate(`/members/${member.id}`),
      })
    }
  }

  const errors = fieldErrors(mutationError)
  const globalCodes = otherFieldErrors(errors, KNOWN_FIELDS)
  const globalError =
    globalCodes.length > 0
      ? translateFieldError(t, globalCodes[0])
      : mutationError && Object.keys(errors).length === 0
        ? errorMessage(mutationError)
        : null

  function fieldError(field: string): string | undefined {
    const code = firstFieldError(errors, field)
    return code ? translateFieldError(t, code) : undefined
  }

  const title = isEdit ? t('Title_Edit') : t('Title_Create')
  const invitationLabel = isEdit ? t('Invite_SendOnEmailChange') : t('Invite_SendOnCreate')

  return (
    <div className="flex flex-col gap-6">
      <h1 className="text-2xl font-semibold tracking-tight">
        {title}
        {isEdit && memberName ? ` — ${memberName}` : ''}
      </h1>

      {isFormLoading ? <MemberDetailsSkeleton /> : null}

      {!isFormLoading && formError ? (
        <MembersError
          message={errorMessage(formError)}
          onRetry={() => {
            if (isEdit) {
              void editForm.refetch()
            } else {
              void createForm.refetch()
            }
          }}
        />
      ) : null}

      {!isFormLoading && !formError ? (
        <form onSubmit={handleSubmit} className="flex flex-col gap-4">
          {globalError ? (
            <Alert variant="destructive">
              <AlertDescription>{globalError}</AlertDescription>
            </Alert>
          ) : null}

          <div className="grid gap-4 md:grid-cols-2">
            <TextField
              id="member-number"
              label={t('Field_MemberNumber')}
              type="number"
              min={1}
              value={values.memberNumber}
              onChange={(value) => update('memberNumber', value)}
              required
              error={fieldError('memberNumber')}
            />

            <TextField
              id="member-first-name"
              label={t('Field_FirstName')}
              value={values.firstName}
              onChange={(value) => update('firstName', value)}
              maxLength={100}
              required
              error={fieldError('firstName')}
            />

            <TextField
              id="member-last-name"
              label={t('Field_LastName')}
              value={values.lastName}
              onChange={(value) => update('lastName', value)}
              maxLength={150}
              required
              error={fieldError('lastName')}
            />

            <TextField
              id="member-email"
              label={t('Field_Email')}
              type="email"
              value={values.email}
              onChange={(value) => update('email', value)}
              maxLength={254}
              readOnly={!canEditEmail}
              required
              help={!canEditEmail ? t('Help_EmailRequiresAdmin') : undefined}
              error={fieldError('email')}
            />

            <TextField
              id="member-phone"
              label={t('Field_Phone')}
              type="tel"
              value={values.phone}
              onChange={(value) => update('phone', value)}
              maxLength={30}
              error={fieldError('phone')}
            />

            <TextField
              id="member-national-id"
              label={t('Field_NationalId')}
              value={values.nationalId}
              onChange={(value) => update('nationalId', value)}
              maxLength={20}
              error={fieldError('nationalId')}
            />

            <TextField
              id="member-alias"
              label={t('Field_Alias')}
              value={values.alias}
              onChange={(value) => update('alias', value)}
              maxLength={100}
              error={fieldError('alias')}
            />

            <TextField
              id="member-coholder"
              label={t('Field_CoHolder')}
              value={values.coHolderName}
              onChange={(value) => update('coHolderName', value)}
              maxLength={200}
              error={fieldError('coHolderName')}
            />

            <TextField
              id="member-joined-on"
              label={t('Field_JoinedOn')}
              type="date"
              value={values.joinedOn}
              onChange={(value) => update('joinedOn', value)}
              required
              error={fieldError('joinedOn')}
            />

            <SelectField
              id="member-fee-type"
              label={t('Field_RecurringFeeType')}
              value={values.recurringFeeTypeId}
              onChange={(value) => update('recurringFeeTypeId', value)}
              options={[
                { value: '', label: t('RecurringFee_None') },
                ...feeTypes.map((feeType) => ({
                  value: String(feeType.id),
                  label: feeType.name,
                })),
              ]}
              error={fieldError('recurringFeeTypeId')}
            />

            <TextField
              id="member-fee-amount"
              label={t('Field_RecurringFeeAmount')}
              inputMode="decimal"
              value={values.recurringFeeAmount}
              onChange={(value) => update('recurringFeeAmount', value)}
              help={t('Help_RecurringFeeAmount')}
              error={amountError ?? fieldError('recurringFeeAmount')}
            />
          </div>

          <div className="flex items-center gap-2">
            <input
              id="member-send-invitation"
              type="checkbox"
              checked={values.sendInvitation}
              onChange={(event) => update('sendInvitation', event.target.checked)}
              aria-label={invitationLabel}
              className="size-4 rounded border border-input accent-primary"
            />
            <Label htmlFor="member-send-invitation" className="text-sm font-normal">
              {invitationLabel}
            </Label>
          </div>

          <p className="text-sm text-muted-foreground">{t('Help_OptionalData')}</p>

          <div className="flex flex-wrap gap-2">
            <Button type="submit" disabled={isSaving}>
              {t('Action_Save')}
            </Button>
            <Button asChild variant="secondary">
              <Link to={isEdit ? `/members/${id}` : '/members'}>{t('Action_Cancel')}</Link>
            </Button>
          </div>
        </form>
      ) : null}
    </div>
  )
}
