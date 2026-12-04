import { useTranslation } from 'react-i18next'

import { translateApiError } from '@/api/errors'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { useMyProfile } from '@/features/me/api'
import { formatDate, formatMoney } from '@/features/fees/format'
import { formatDateTime } from '@/features/settings/format'
import { errorCode } from '@/features/fees/useMyFees'

type Row = {
  key: string
  label: string
  value: string | null
}

function MyDataSkeleton() {
  return (
    <div className="flex flex-col gap-4" aria-hidden="true">
      <Skeleton className="h-56 w-full" />
      <Skeleton className="h-28 w-full" />
    </div>
  )
}

/**
 * Mis datos (RGPD): la persona con sesión ve su ficha y se descarga el JSON
 * con sus cuotas, su historial y los emails que ha recibido. El id nunca
 * viaja en la URL: lo pone el servidor desde la sesión.
 */
export function MyDataPage() {
  const { t, i18n } = useTranslation(['mydata', 'common', 'members', 'settings'])
  const { data, isPending, isError, error, isFetching, refetch } = useMyProfile()
  const language = i18n.language

  const header = (
    <div className="flex flex-col gap-1">
      <h1 className="text-2xl font-semibold tracking-tight">{t('MyData_Title')}</h1>
      <p className="text-sm text-muted-foreground">{t('MyData_Subtitle')}</p>
    </div>
  )

  if (isPending) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <MyDataSkeleton />
      </div>
    )
  }

  if (isError || !data) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <Card>
          <CardContent className="flex flex-col items-start gap-4">
            <p role="alert" className="text-sm text-destructive">
              {translateApiError(t, { code: errorCode(error) })}
            </p>
            <Button onClick={() => void refetch()} disabled={isFetching}>
              {t('common:Common_Retry')}
            </Button>
          </CardContent>
        </Card>
      </div>
    )
  }

  const member = data.member
  const rows: Row[] = [
    {
      key: 'memberNumber',
      label: t('MyData_Field_MemberNumber'),
      value: member.memberNumber === null ? null : String(member.memberNumber),
    },
    {
      key: 'name',
      label: t('MyData_Field_Name'),
      value: `${member.firstName} ${member.lastName}`.trim() || null,
    },
    { key: 'alias', label: t('MyData_Field_Alias'), value: member.alias },
    { key: 'email', label: t('MyData_Field_Email'), value: member.email },
    { key: 'phone', label: t('MyData_Field_Phone'), value: member.phone },
    { key: 'nationalId', label: t('MyData_Field_NationalId'), value: member.nationalId },
    {
      key: 'coHolderName',
      label: t('MyData_Field_CoHolder'),
      value: member.coHolderName,
    },
    {
      key: 'joinedOn',
      label: t('MyData_Field_JoinedOn'),
      // En una cuenta técnica esa fecha es la de creación, no la de alta.
      value: member.isSystemAccount ? null : formatDate(member.joinedOn, language),
    },
    {
      key: 'leftOn',
      label: t('MyData_Field_LeftOn'),
      value: member.leftOn ? formatDate(member.leftOn, language) : null,
    },
    {
      key: 'leaveReason',
      label: t('MyData_Field_LeaveReason'),
      value: member.leaveReason ? t(`members:LeaveReason_${member.leaveReason}`) : null,
    },
    {
      key: 'roles',
      label: t('MyData_Field_Roles'),
      value: member.roles.length
        ? member.roles.map((role) => t(`settings:Roles_Role_${role}`)).join(', ')
        : null,
    },
    {
      key: 'lastLogin',
      label: t('MyData_Field_LastLogin'),
      value: member.lastLoginAtUtc ? formatDateTime(member.lastLoginAtUtc) : null,
    },
    {
      key: 'recurringFee',
      label: t('MyData_Field_RecurringFee'),
      value:
        member.recurringFeeAmount === null
          ? null
          : member.recurringFeeTypeName
            ? `${formatMoney(member.recurringFeeAmount, language)} · ${member.recurringFeeTypeName}`
            : formatMoney(member.recurringFeeAmount, language),
    },
    { key: 'notes', label: t('MyData_Field_Notes'), value: member.notes },
  ].filter((row) => Boolean(row.value))

  const contactEmail = data.associationContactEmail

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-2">
        {header}
        {member.isSystemAccount ? (
          <Badge variant="outline" className="self-start">
            {t('MyData_SystemAccount')}
          </Badge>
        ) : null}
      </div>

      <Card>
        <CardHeader>
          <CardTitle>{t('MyData_PersonalTitle')}</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-6">
          <dl className="grid gap-x-6 gap-y-4 sm:grid-cols-2">
            {rows.map((row) => (
              <div key={row.key} className="flex min-w-0 flex-col gap-0.5">
                <dt className="text-xs font-medium text-muted-foreground">{row.label}</dt>
                <dd className="text-sm break-words whitespace-pre-line">{row.value}</dd>
              </div>
            ))}
          </dl>

          <div className="flex">
            <Button asChild variant="outline" className="w-full sm:w-auto">
              {/* El servidor responde con Content-Disposition: attachment. */}
              <a href="/api/v1/me/export" download>
                {t('MyData_Download')}
              </a>
            </Button>
          </div>
        </CardContent>
      </Card>

      {member.capital ? (
        <Card>
          <CardHeader>
            <CardTitle>{t('MyData_CapitalTitle')}</CardTitle>
          </CardHeader>
          <CardContent className="flex flex-col gap-4">
            <p className="text-sm font-medium">
              {t('MyData_CapitalBalance', {
                p0: formatMoney(member.capital.balance, language),
              })}
            </p>

            {member.capital.entries.length === 0 ? (
              <p className="text-sm text-muted-foreground">{t('MyData_CapitalEmpty')}</p>
            ) : (
              <ul className="flex flex-col gap-2">
                {member.capital.entries.map((entry, index) => (
                  <li
                    key={`${entry.entryDate}-${index}`}
                    className="flex flex-col gap-0.5 rounded-md border border-border px-3 py-2 text-sm sm:flex-row sm:items-center sm:justify-between"
                  >
                    <span>
                      {formatDate(entry.entryDate, language)}
                      {entry.concept ? ` · ${entry.concept}` : ''}
                    </span>
                    <span className="font-medium">
                      {formatMoney(entry.amount, language)}
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </CardContent>
        </Card>
      ) : null}

      <Card>
        <CardHeader>
          <CardTitle>{t('MyData_HelpTitle')}</CardTitle>
        </CardHeader>
        <CardContent className="flex flex-col gap-3 text-sm">
          <p>
            {contactEmail ? (
              <>
                {t('MyData_CorrectionPrefix')}{' '}
                <a
                  href={`mailto:${contactEmail}`}
                  className="font-medium underline underline-offset-4"
                >
                  {contactEmail}
                </a>
                .
              </>
            ) : (
              t('MyData_CorrectionNoEmail')
            )}
          </p>
          <p>
            <a href="/Privacy" className="font-medium underline underline-offset-4">
              {t('MyData_PrivacyLink')}
            </a>
          </p>
        </CardContent>
      </Card>
    </div>
  )
}
