import { useEffect, useState, type FormEvent } from 'react'
import type { TFunction } from 'i18next'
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
import { Label } from '@/components/ui/label'
import { SelectField, TextField } from '@/features/members/MembersUi'
import {
  MemberApiError,
  useAnonymizeMember,
  useChangeMemberEmail,
  useConvertMember,
  useInviteMember,
  useLeaveForm,
  useLeaveMember,
  useRejoinForm,
  useRejoinMember,
  useUpdateLeave,
} from '@/features/members/api'
import {
  fieldErrors,
  firstFieldError,
  otherFieldErrors,
  useMemberErrorMessage,
} from '@/features/members/errors'
import {
  LEAVE_REASONS,
  type LeaveReason,
  type MemberDetails,
  type MemberSummary,
} from '@/features/members/types'

function leaveReasonOptions(t: TFunction) {
  return [
    { value: '', label: '' },
    ...LEAVE_REASONS.map((reason) => ({
      value: reason,
      label: t(`LeaveReason_${reason}`),
    })),
  ]
}

function useGlobalError(error: unknown, knownFields: string[]) {
  const { t } = useTranslation('members')
  const errorMessage = useMemberErrorMessage()
  const errors = fieldErrors(error)
  const codes = otherFieldErrors(errors, knownFields)

  if (codes.length > 0) {
    return translateFieldError(t, codes[0])
  }

  if (error && Object.keys(errors).length === 0) {
    return errorMessage(error)
  }

  return null
}

export function LeaveMemberDialog({
  memberId,
  memberName,
  onDone,
}: {
  memberId: number
  memberName: string
  onDone: () => void
}) {
  const { t } = useTranslation('members')
  const [open, setOpen] = useState(false)
  const [leftOn, setLeftOn] = useState('')
  const [reason, setReason] = useState<LeaveReason | ''>('')

  const form = useLeaveForm(memberId, leftOn || undefined, open)
  const leave = useLeaveMember(memberId, onDone)
  const errorMessage = useMemberErrorMessage()
  const errors = fieldErrors(leave.error)
  const globalError = useGlobalError(leave.error, ['leftOn', 'leaveReason'])

  useEffect(() => {
    if (open && leftOn === '' && form.data) {
      setLeftOn(form.data.defaultLeftOn)
    }
  }, [open, leftOn, form.data])

  function handleOpenChange(next: boolean) {
    setOpen(next)
    if (!next) {
      setLeftOn('')
      setReason('')
      leave.reset()
    }
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!leftOn || !reason) {
      return
    }

    leave.mutate(
      { leftOn, leaveReason: reason },
      {
        onSuccess: () => {
          handleOpenChange(false)
        },
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogTrigger asChild>
        <Button type="button" variant="destructive">
          {t('Action_Leave')}
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>
            {t('Title_Leave')} — {memberName}
          </DialogTitle>
          <DialogDescription>{t('Leave_ImmediateInfo')}</DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="flex flex-col gap-4">
          {form.isError ? (
            <Alert variant="destructive">
              <AlertDescription>{errorMessage(form.error)}</AlertDescription>
            </Alert>
          ) : null}

          {globalError ? (
            <Alert variant="destructive">
              <AlertDescription>{globalError}</AlertDescription>
            </Alert>
          ) : null}

          <TextField
            id="leave-date"
            label={t('Field_LeftOn')}
            type="date"
            value={leftOn}
            onChange={setLeftOn}
            required
            error={
              firstFieldError(errors, 'leftOn')
                ? translateFieldError(t, firstFieldError(errors, 'leftOn')!)
                : undefined
            }
          />

          <p className="text-sm text-muted-foreground">
            {t('Leave_ChargesInfo', { p0: form.data?.chargesToCancel ?? 0 })}
          </p>

          <SelectField
            id="leave-reason"
            label={t('Field_LeaveReason')}
            value={reason}
            onChange={(value) => setReason(value as LeaveReason | '')}
            options={leaveReasonOptions(t)}
            required
            error={
              firstFieldError(errors, 'leaveReason')
                ? translateFieldError(t, firstFieldError(errors, 'leaveReason')!)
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
              variant="destructive"
              disabled={leave.isPending || !leftOn || !reason}
            >
              {t('Action_ConfirmLeave')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

export function EditLeaveDialog({
  member,
  onDone,
}: {
  member: MemberSummary
  onDone: () => void
}) {
  const { t } = useTranslation('members')
  const [open, setOpen] = useState(false)
  const [leftOn, setLeftOn] = useState(member.leftOn ?? '')
  const [reason, setReason] = useState<LeaveReason | ''>(member.leaveReason ?? '')

  const update = useUpdateLeave(member.id)
  const errors = fieldErrors(update.error)
  const globalError = useGlobalError(update.error, ['leftOn', 'leaveReason'])

  function handleOpenChange(next: boolean) {
    setOpen(next)
    if (!next) {
      setLeftOn(member.leftOn ?? '')
      setReason(member.leaveReason ?? '')
      update.reset()
    }
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!leftOn || !reason) {
      return
    }

    update.mutate(
      { leftOn, leaveReason: reason },
      {
        onSuccess: () => {
          handleOpenChange(false)
          onDone()
        },
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogTrigger asChild>
        <Button type="button" variant="secondary" size="sm">
          {t('Action_EditLeave')}
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>
            {t('Title_EditLeave')} — {member.fullName}
          </DialogTitle>
          <DialogDescription>{t('EditLeave_Info')}</DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="flex flex-col gap-4">
          {globalError ? (
            <Alert variant="destructive">
              <AlertDescription>{globalError}</AlertDescription>
            </Alert>
          ) : null}

          <TextField
            id="edit-leave-date"
            label={t('Field_LeftOn')}
            type="date"
            value={leftOn}
            onChange={setLeftOn}
            required
            error={
              firstFieldError(errors, 'leftOn')
                ? translateFieldError(t, firstFieldError(errors, 'leftOn')!)
                : undefined
            }
          />

          <SelectField
            id="edit-leave-reason"
            label={t('Field_LeaveReason')}
            value={reason}
            onChange={(value) => setReason(value as LeaveReason | '')}
            options={leaveReasonOptions(t)}
            required
            error={
              firstFieldError(errors, 'leaveReason')
                ? translateFieldError(t, firstFieldError(errors, 'leaveReason')!)
                : undefined
            }
          />

          <DialogFooter>
            <DialogClose asChild>
              <Button type="button" variant="outline">
                {t('Action_Cancel')}
              </Button>
            </DialogClose>
            <Button type="submit" disabled={update.isPending || !leftOn || !reason}>
              {t('Action_Save')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

export function RejoinMemberDialog({
  memberId,
  memberName,
  onDone,
}: {
  memberId: number
  memberName: string
  onDone: () => void
}) {
  const { t } = useTranslation('members')
  const [open, setOpen] = useState(false)
  const [joinedOn, setJoinedOn] = useState('')

  const form = useRejoinForm(memberId, open)
  const rejoin = useRejoinMember(memberId)
  const errorMessage = useMemberErrorMessage()
  const errors = fieldErrors(rejoin.error)
  const globalError = useGlobalError(rejoin.error, ['joinedOn'])

  useEffect(() => {
    if (open && joinedOn === '' && form.data) {
      setJoinedOn(form.data.today)
    }
  }, [open, joinedOn, form.data])

  function handleOpenChange(next: boolean) {
    setOpen(next)
    if (!next) {
      setJoinedOn('')
      rejoin.reset()
    }
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!joinedOn) {
      return
    }

    rejoin.mutate(
      { joinedOn },
      {
        onSuccess: () => {
          handleOpenChange(false)
          onDone()
        },
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogTrigger asChild>
        <Button type="button" variant="secondary">
          {t('Action_Rejoin')}
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>
            {t('Title_Rejoin')} — {memberName}
          </DialogTitle>
          <DialogDescription>{t('Field_NewJoinedOn')}</DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="flex flex-col gap-4">
          {form.isError ? (
            <Alert variant="destructive">
              <AlertDescription>{errorMessage(form.error)}</AlertDescription>
            </Alert>
          ) : null}

          {globalError ? (
            <Alert variant="destructive">
              <AlertDescription>{globalError}</AlertDescription>
            </Alert>
          ) : null}

          <TextField
            id="rejoin-date"
            label={t('Field_NewJoinedOn')}
            type="date"
            value={joinedOn}
            onChange={setJoinedOn}
            required
            error={
              firstFieldError(errors, 'joinedOn')
                ? translateFieldError(t, firstFieldError(errors, 'joinedOn')!)
                : undefined
            }
          />

          <DialogFooter>
            <DialogClose asChild>
              <Button type="button" variant="outline">
                {t('Action_Cancel')}
              </Button>
            </DialogClose>
            <Button type="submit" disabled={rejoin.isPending || !joinedOn}>
              {t('Action_ConfirmRejoin')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

export function ConvertMemberDialog({
  memberId,
  memberName,
  onDone,
}: {
  memberId: number
  memberName: string
  onDone: () => void
}) {
  const { t } = useTranslation('members')
  const errorMessage = useMemberErrorMessage()
  const [open, setOpen] = useState(false)
  const convert = useConvertMember(memberId)

  function errorText(): string | null {
    if (!convert.error) {
      return null
    }

    if (convert.error instanceof MemberApiError) {
      const code = convert.error.problem?.code
      if (code === 'members.not_admin') {
        return t('Convert_Error_NotAdmin')
      }
      if (code === 'members.member_has_data') {
        return t('Convert_Error_HasData')
      }
    }

    return errorMessage(convert.error)
  }

  function handleConfirm() {
    convert.mutate(undefined, {
      onSuccess: () => {
        setOpen(false)
        onDone()
      },
    })
  }

  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild>
        <Button type="button" variant="destructive">
          {t('Action_ConvertToSystemAccount')}
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t('Action_ConvertToSystemAccount')}</DialogTitle>
          <DialogDescription>{t('Convert_Warning')}</DialogDescription>
        </DialogHeader>

        <p className="text-sm font-medium">{t('Convert_Confirm', { p0: memberName })}</p>

        {errorText() ? (
          <Alert variant="destructive">
            <AlertDescription>{errorText()}</AlertDescription>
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
            variant="destructive"
            onClick={handleConfirm}
            disabled={convert.isPending}
          >
            {t('Action_ConvertToSystemAccount')}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}

export function AnonymizeMemberDialog({
  details,
  onDone,
}: {
  details: MemberDetails
  onDone: () => void
}) {
  const { t } = useTranslation('members')
  const errorMessage = useMemberErrorMessage()
  const [open, setOpen] = useState(false)
  const [confirmation, setConfirmation] = useState('')
  const [atMemberRequest, setAtMemberRequest] = useState(false)
  const anonymize = useAnonymizeMember(details.member.id)

  const expected = details.member.memberNumber?.toString() ?? ''
  const requiresRequest = details.requiresSuppressionRequest
  const disabled =
    anonymize.isPending || confirmation.trim().length === 0 || (requiresRequest && !atMemberRequest)

  function handleOpenChange(next: boolean) {
    setOpen(next)
    if (!next) {
      setConfirmation('')
      setAtMemberRequest(false)
      anonymize.reset()
    }
  }

  function errorText(): string | null {
    if (!anonymize.error) {
      return null
    }

    if (anonymize.error instanceof MemberApiError) {
      const code = anonymize.error.problem?.code
      switch (code) {
        case 'members.confirmation_mismatch':
          return t('Anonymize_NumberMismatch', { p0: expected })
        case 'members.retention_not_elapsed':
          return t('Anonymize_Error_Retention')
        case 'members.not_left':
          return t('Anonymize_Error_NotLeft')
        case 'members.already_anonymized':
          return t('Anonymize_Error_Already')
        case 'members.admin_not_active':
          return t('Anonymize_Error_Admin')
        default:
          break
      }
    }

    return errorMessage(anonymize.error)
  }

  function handleConfirm() {
    anonymize.mutate(
      { confirmation, atMemberRequest },
      {
        onSuccess: () => {
          handleOpenChange(false)
          onDone()
        },
      },
    )
  }

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogTrigger asChild>
        <Button type="button" variant="destructive">
          {t('Action_Anonymize')}
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t('Anonymize_Title')}</DialogTitle>
          <DialogDescription>{t('Anonymize_Warning')}</DialogDescription>
        </DialogHeader>

        {details.hasPendingCharges ? (
          <Alert>
            <AlertDescription>
              {t('Anonymize_PendingCharges', { p0: details.member.memberNumber })}
            </AlertDescription>
          </Alert>
        ) : null}

        {requiresRequest ? (
          <div className="flex flex-col gap-3">
            <p className="text-sm text-destructive">{t('Anonymize_RetentionWarning')}</p>
            <div className="flex items-start gap-2">
              <input
                id="anonymize-request"
                type="checkbox"
                checked={atMemberRequest}
                onChange={(event) => setAtMemberRequest(event.target.checked)}
                aria-label={t('Anonymize_RequestLabel')}
                className="mt-0.5 size-4 rounded border border-input accent-primary"
              />
              <Label htmlFor="anonymize-request" className="text-sm font-normal">
                {t('Anonymize_RequestLabel')}
              </Label>
            </div>
          </div>
        ) : null}

        <TextField
          id="anonymize-confirmation"
          label={t('Anonymize_ConfirmLabel', { p0: expected })}
          value={confirmation}
          onChange={setConfirmation}
          inputMode="numeric"
          autoComplete="off"
          required
        />

        {errorText() ? (
          <Alert variant="destructive">
            <AlertDescription>{errorText()}</AlertDescription>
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
            variant="destructive"
            onClick={handleConfirm}
            disabled={disabled}
          >
            {t('Action_Anonymize')}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}

export function ChangeEmailDialog({
  member,
  onDone,
}: {
  member: MemberSummary
  onDone: () => void
}) {
  const { t } = useTranslation('members')
  const [open, setOpen] = useState(false)
  const [email, setEmail] = useState(member.email ?? '')
  const change = useChangeMemberEmail(member.id)
  const errors = fieldErrors(change.error)
  const globalError = useGlobalError(change.error, ['email'])

  function handleOpenChange(next: boolean) {
    setOpen(next)
    if (!next) {
      setEmail(member.email ?? '')
      change.reset()
    }
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const trimmed = email.trim()
    if (!trimmed) {
      return
    }

    change.mutate(trimmed, {
      onSuccess: () => {
        handleOpenChange(false)
        onDone()
      },
    })
  }

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogTrigger asChild>
        <Button type="button" variant="secondary">
          {t('Action_ChangeEmail')}
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>
            {t('Title_ChangeEmail')} — {member.fullName}
          </DialogTitle>
          <DialogDescription>{t('ChangeEmail_Info')}</DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="flex flex-col gap-4">
          {globalError ? (
            <Alert variant="destructive">
              <AlertDescription>{globalError}</AlertDescription>
            </Alert>
          ) : null}

          <TextField
            id="change-email"
            label={t('Field_NewEmail')}
            type="email"
            autoComplete="off"
            value={email}
            onChange={setEmail}
            required
            error={
              firstFieldError(errors, 'email')
                ? translateFieldError(t, firstFieldError(errors, 'email')!)
                : undefined
            }
          />

          <DialogFooter>
            <DialogClose asChild>
              <Button type="button" variant="outline">
                {t('Action_Cancel')}
              </Button>
            </DialogClose>
            <Button type="submit" disabled={change.isPending || !email.trim()}>
              {t('Action_Save')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

export function InviteMemberButton({
  member,
  onDone,
}: {
  member: MemberSummary
  onDone: (sent: boolean) => void
}) {
  const { t } = useTranslation('members')
  const invite = useInviteMember(member.id)
  const errorMessage = useMemberErrorMessage()

  return (
    <div className="flex flex-col gap-2">
      <Button
        type="button"
        variant="secondary"
        disabled={invite.isPending}
        onClick={() =>
          invite.mutate(undefined, {
            onSuccess: (data) => onDone(data.sent),
          })
        }
      >
        {member.invitedAtUtc ? t('Invite_Resend') : t('Invite_Send')}
      </Button>
      {invite.isError ? (
        <Alert variant="destructive">
          <AlertDescription>{errorMessage(invite.error)}</AlertDescription>
        </Alert>
      ) : null}
    </div>
  )
}
