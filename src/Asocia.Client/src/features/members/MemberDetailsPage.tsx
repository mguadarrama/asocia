import { useState, type ReactNode } from 'react'
import type { TFunction } from 'i18next'
import { useTranslation } from 'react-i18next'
import { Link, useNavigate, useParams } from 'react-router'

import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Separator } from '@/components/ui/separator'
import { useCan } from '@/app/permissions'
import { CapitalSection } from '@/features/members/CapitalSection'
import { MemberDetailsSkeleton, MembersError, MembersSkeleton } from '@/features/members/MembersUi'
import {
  AnonymizeMemberDialog,
  ChangeEmailDialog,
  ConvertMemberDialog,
  EditLeaveDialog,
  InviteMemberButton,
  LeaveMemberDialog,
  RejoinMemberDialog,
} from '@/features/members/MemberDialogs'
import { useMemberDetails, useMemberHistory } from '@/features/members/api'
import { useMemberErrorMessage } from '@/features/members/errors'
import {
  formatAmount,
  formatDate,
  formatDateTime,
  formatHistoryDetails,
} from '@/features/members/format'
import type { MemberHistoryEntry, MemberSummary } from '@/features/members/types'

function DetailItem({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-1">
      <dt className="text-sm font-medium text-muted-foreground">{label}</dt>
      <dd className="text-sm break-words">{children}</dd>
    </div>
  )
}

function statusText(member: MemberSummary, t: TFunction) {
  if (member.isActive) {
    return t('Status_Active')
  }

  return t('Details_LeftInfo', {
    p0: member.leftOn ? formatDate(member.leftOn) : '',
    p1: member.leaveReason ? t(`LeaveReason_${member.leaveReason}`) : '',
  })
}

function accessText(member: MemberSummary, t: TFunction) {
  if (member.lastLoginAtUtc) {
    return t('Access_LastLogin', { p0: formatDateTime(member.lastLoginAtUtc) })
  }

  if (member.invitedAtUtc) {
    return t('Access_Invited', { p0: formatDateTime(member.invitedAtUtc) })
  }

  return t('Access_Never')
}

function invitationText(
  status: string,
  at: string | null,
  t: TFunction,
): string {
  switch (status) {
    case 'pending':
      return t('Invitation_Pending')
    case 'sent':
      return t('Invitation_Sent', { p0: at ? formatDateTime(at) : '—' })
    case 'failed':
      return t('Invitation_Failed')
    default:
      return t('Invitation_None')
  }
}

function historyText(
  entry: MemberHistoryEntry,
  t: TFunction,
) {
  if (entry.kind === 'Anonymized' || entry.kind === 'AnonymizedAtRequest') {
    const key =
      entry.kind === 'AnonymizedAtRequest' ? 'History_AnonymizedAtRequest' : 'History_Anonymized'
    return t(key, {
      p0: entry.actorName ?? '',
      p1: formatDateTime(entry.occurredAtUtc),
    })
  }

  const base = t(`History_${entry.kind}`)
  const details = formatHistoryDetails(entry.details)
  return details ? `${base} (${details})` : base
}

export function MemberDetailsPage() {
  const { t, i18n } = useTranslation('members')
  const { id: idParam } = useParams()
  const navigate = useNavigate()
  const id = Number(idParam)
  const errorMessage = useMemberErrorMessage()
  const can = useCan()
  const canManage = can('secretary')
  const canChangeAnyEmail = can('secretary')

  const [notice, setNotice] = useState<string | null>(null)
  const details = useMemberDetails(id)
  const history = useMemberHistory(id, details.isSuccess)

  if (!Number.isInteger(id) || id <= 0) {
    return (
      <div className="flex flex-col gap-6">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Title_Details')}</h1>
        <p>{t('errors.members.not_found', { ns: 'common' })}</p>
      </div>
    )
  }

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-2">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Title_Details')}</h1>
        <Link to="/members" className="text-sm underline-offset-4 hover:underline">
          {t('Action_Back')}
        </Link>
      </div>

      {notice ? (
        <Alert>
          <AlertDescription>{notice}</AlertDescription>
        </Alert>
      ) : null}

      {details.isPending ? <MemberDetailsSkeleton /> : null}

      {details.isError ? (
        <MembersError
          message={errorMessage(details.error)}
          onRetry={() => void details.refetch()}
        />
      ) : null}

      {details.data ? (
        <>
          <div className="flex flex-wrap items-center gap-2">
            <h2 className="text-xl font-semibold tracking-tight">
              {details.data.member.fullName}
            </h2>
            {details.data.isAnonymized ? (
              <Badge variant="secondary">{t('Field_Anonymized')}</Badge>
            ) : null}
          </div>

          {details.data.isAnonymized ? (
            <p className="text-sm text-muted-foreground">{t('Details_AnonymizedNotice')}</p>
          ) : null}

          <dl className="grid gap-4 sm:grid-cols-2">
            <DetailItem label={t('Field_MemberNumber')}>
              {details.data.member.memberNumber ?? '—'}
            </DetailItem>

            {!details.data.isAnonymized ? (
              <>
                <DetailItem label={t('Field_Email')}>
                  {details.data.member.email ?? '—'}
                </DetailItem>
                <DetailItem label={t('Field_Phone')}>
                  {details.data.member.phone ?? '—'}
                </DetailItem>
                <DetailItem label={t('Field_NationalId')}>
                  {details.data.member.nationalId ?? '—'}
                </DetailItem>
                <DetailItem label={t('Field_Alias')}>
                  {details.data.member.alias ?? '—'}
                </DetailItem>
                <DetailItem label={t('Field_CoHolder')}>
                  {details.data.member.coHolderName ?? '—'}
                </DetailItem>
              </>
            ) : null}

            <DetailItem label={t('Column_Status')}>
              {statusText(details.data.member, t)}
            </DetailItem>
            <DetailItem label={t('Field_JoinedOn')}>
              {formatDate(details.data.member.joinedOn)}
            </DetailItem>
            <DetailItem label={t('Field_LeftOn')}>
              {details.data.member.leftOn ? formatDate(details.data.member.leftOn) : '—'}
            </DetailItem>
            {details.data.member.leftOn && details.data.member.leaveReason ? (
              <DetailItem label={t('Field_LeaveReason')}>
                {t(`LeaveReason_${details.data.member.leaveReason}`)}
              </DetailItem>
            ) : null}
            <DetailItem label={t('Field_RecurringFeeType')}>
              {details.data.member.recurringFeeTypeName ?? t('RecurringFee_None')}
            </DetailItem>
            {details.data.member.effectiveRecurringFeeAmount !== null ? (
              <DetailItem label={t('Field_RecurringFeeAmount')}>
                {formatAmount(
                  details.data.member.effectiveRecurringFeeAmount,
                  i18n.language,
                )}
              </DetailItem>
            ) : null}
            {!details.data.isAnonymized ? (
              <DetailItem label={t('Field_Access')}>
                {accessText(details.data.member, t)}
              </DetailItem>
            ) : null}
            {!details.data.isAnonymized ? (
              <DetailItem label={t('Field_Invitation')}>
                {invitationText(
                  details.data.invitationStatus,
                  details.data.invitationStatusAtUtc,
                  t,
                )}
              </DetailItem>
            ) : null}
            {details.data.member.anonymizedAtUtc ? (
              <DetailItem label={t('Field_AnonymizedAt')}>
                {formatDateTime(details.data.member.anonymizedAtUtc)}
              </DetailItem>
            ) : null}
          </dl>

          <Separator />

          <div className="flex flex-wrap items-start gap-2">
            {canManage && !details.data.isAnonymized ? (
              <Button asChild>
                <Link to={`/members/${details.data.member.id}/edit`}>{t('Action_Edit')}</Link>
              </Button>
            ) : null}

            {(details.data.hasBoardRole || canChangeAnyEmail) &&
            !details.data.isAnonymized &&
            details.data.member.isActive &&
            details.data.member.email ? (
              <ChangeEmailDialog
                member={details.data.member}
                onDone={() => setNotice(t('ChangeEmail_Done'))}
              />
            ) : null}

            {canManage &&
            !details.data.isAnonymized &&
            details.data.member.isActive &&
            details.data.member.email ? (
              <InviteMemberButton
                member={details.data.member}
                onDone={(sent) => setNotice(sent ? t('Invite_Sent') : null)}
              />
            ) : null}

            {canManage && !details.data.isAnonymized && details.data.member.isActive ? (
              <LeaveMemberDialog
                memberId={details.data.member.id}
                memberName={details.data.member.fullName}
                onDone={() => setNotice(t('Leave_Done'))}
              />
            ) : null}

            {canManage && !details.data.isAnonymized && !details.data.member.isActive ? (
              <RejoinMemberDialog
                memberId={details.data.member.id}
                memberName={details.data.member.fullName}
                onDone={() => setNotice(t('Rejoin_Done'))}
              />
            ) : null}

            {canManage && !details.data.isAnonymized && details.data.member.leftOn ? (
              <EditLeaveDialog
                member={details.data.member}
                onDone={() => setNotice(t('LeaveUpdate_Done'))}
              />
            ) : null}

            {details.data.canConvertToSystemAccount ? (
              <ConvertMemberDialog
                memberId={details.data.member.id}
                memberName={details.data.member.fullName}
                onDone={() =>
                  navigate('/members', { state: { notice: t('Convert_Done') } })
                }
              />
            ) : null}

            {details.data.canAnonymize ? (
              <AnonymizeMemberDialog
                details={details.data}
                onDone={() => setNotice(t('Anonymize_Done'))}
              />
            ) : null}

            <Button asChild variant="secondary">
              <Link to="/members">{t('Action_Back')}</Link>
            </Button>
          </div>

          {details.data.canConvertToSystemAccount ? (
            <p className="text-sm text-muted-foreground">{t('Convert_Warning')}</p>
          ) : null}

          {details.data.capitalEnabled ? (
            <>
              <Separator />
              <CapitalSection
                memberId={details.data.member.id}
                canManage={can('treasury') && !details.data.isAnonymized}
              />
            </>
          ) : null}

          <Separator />

          <section className="flex flex-col gap-3">
            <h3 className="text-lg font-semibold tracking-tight">{t('History_Title')}</h3>

            {history.isPending ? <MembersSkeleton rows={3} /> : null}

            {history.isError ? (
              <MembersError
                message={errorMessage(history.error)}
                onRetry={() => void history.refetch()}
              />
            ) : null}

            {history.data ? (
              history.data.items.length === 0 ? (
                <p className="text-sm text-muted-foreground">{t('History_Empty')}</p>
              ) : (
                <ul className="flex flex-col gap-2">
                  {history.data.items.map((entry, index) => (
                    <li
                      key={`${entry.kind}-${entry.occurredAtUtc}-${index}`}
                      className="rounded-md border border-border px-3 py-2 text-sm"
                    >
                      {historyText(entry, t)}
                    </li>
                  ))}
                </ul>
              )
            ) : null}
          </section>
        </>
      ) : null}
    </div>
  )
}
