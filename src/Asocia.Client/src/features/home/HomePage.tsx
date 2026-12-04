import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'

import { useMe } from '@/api/me'
import { translateApiError } from '@/api/errors'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardAction, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { formatMoney } from '@/features/fees/format'
import { errorCode } from '@/features/fees/useMyFees'
import { formatDateTime } from '@/features/settings/format'
import { useHomeSummary, type HomeSummary } from '@/features/home/api'

type StatProps = {
  label: string
  value: string
  to?: string
}

/** Una cifra del resumen. Si lleva enlace, el valor es la forma de ir a su pantalla. */
function Stat({ label, value, to }: StatProps) {
  return (
    <div className="flex min-w-0 flex-col gap-1">
      <dt className="text-xs font-medium text-muted-foreground">{label}</dt>
      <dd className="text-lg font-semibold tabular-nums">
        {to ? (
          <Link to={to} className="underline-offset-4 hover:underline">
            {value}
          </Link>
        ) : (
          value
        )}
      </dd>
    </div>
  )
}

function MemberCard({ member }: { member: NonNullable<HomeSummary['member']> }) {
  const { t, i18n } = useTranslation(['common'])
  const language = i18n.language

  return (
    <Card>
      <CardHeader>
        <CardTitle>{t('Home_MyFees_Title')}</CardTitle>
        <CardAction>
          <Button asChild variant="link" size="sm">
            <Link to="/my-fees">{t('Home_MyFees_Link')}</Link>
          </Button>
        </CardAction>
      </CardHeader>
      <CardContent className="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
        <div className="flex flex-col gap-1">
          <span className="text-sm text-muted-foreground">{t('Home_MyFees_Pending')}</span>
          <span className="text-2xl font-semibold tabular-nums">
            {formatMoney(member.pendingAmount, language)}
          </span>
        </div>
        <div className="flex items-center gap-3">
          {member.pendingCount > 0 ? (
            <Badge>{t('Home_MyFees_Count', { count: member.pendingCount })}</Badge>
          ) : (
            <Badge variant="secondary">{t('Home_MyFees_UpToDate')}</Badge>
          )}
          <Button asChild variant="outline" size="sm">
            <Link to="/my-data">{t('Nav_MyData')}</Link>
          </Button>
        </div>
      </CardContent>
    </Card>
  )
}

function TreasuryCard({ treasury }: { treasury: NonNullable<HomeSummary['treasury']> }) {
  const { t, i18n } = useTranslation(['common', 'banking'])

  const lastImport = treasury.lastImportAtUtc
    ? t('Home_Tile_BankSubtitle', { p0: formatDateTime(treasury.lastImportAtUtc) })
    : t('Home_Tile_NoStatement')

  return (
    <Card>
      <CardHeader>
        <CardTitle>{t('Nav_Group_Treasury')}</CardTitle>
      </CardHeader>
      <CardContent className="flex flex-col gap-5">
        <dl className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <Stat
            label={t('Home_Tile_Reconcile')}
            value={String(treasury.incomesToReview)}
            to="/banking/reconcile"
          />
          <Stat
            label={t('Home_Tile_Unclassified')}
            value={String(treasury.unclassifiedMovements)}
            to="/ledger/classify"
          />
          <Stat
            label={t('Home_Tile_Overdue')}
            value={t('Home_Tile_OverdueValue', {
              p0: String(treasury.overdueCharges),
              p1: formatMoney(treasury.overdueAmount, i18n.language),
            })}
            to="/fees/charges"
          />
          <Stat label={t('Home_Tile_LastImport')} value={lastImport} />
        </dl>
        <div className="flex flex-wrap gap-2">
          <Button asChild>
            <Link to="/banking/import">{t('banking:Import_Title')}</Link>
          </Button>
          <Button asChild variant="outline">
            <Link to="/banking/reconcile">{t('banking:Reconcile_Title')}</Link>
          </Button>
        </div>
      </CardContent>
    </Card>
  )
}

function SecretaryCard({ secretary }: { secretary: NonNullable<HomeSummary['secretary']> }) {
  const { t } = useTranslation(['common', 'members'])

  return (
    <Card>
      <CardHeader>
        <CardTitle>{t('members:Nav_Members')}</CardTitle>
        <CardAction>
          <Button asChild variant="link" size="sm">
            <Link to="/members">{t('Home_Secretary_Link')}</Link>
          </Button>
        </CardAction>
      </CardHeader>
      <CardContent>
        <dl className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
          <Stat label={t('Home_Secretary_Joined')} value={String(secretary.joinedLast30Days)} />
          <Stat label={t('Home_Secretary_Left')} value={String(secretary.leftLast30Days)} />
          <Stat
            label={t('Home_Secretary_WithoutEmail')}
            value={String(secretary.activeWithoutEmail)}
          />
          <Stat
            label={t('Home_Secretary_FailedInvitations')}
            value={String(secretary.failedInvitations)}
          />
          <Stat
            label={t('Home_Secretary_PendingAnonymizations')}
            value={String(secretary.pendingAnonymizations)}
          />
        </dl>
      </CardContent>
    </Card>
  )
}

function AccountsCard({ accounts }: { accounts: NonNullable<HomeSummary['accounts']> }) {
  const { t, i18n } = useTranslation(['common'])
  const language = i18n.language

  return (
    <Card>
      <CardHeader>
        <CardTitle>{t('Home_Accounts_Title')}</CardTitle>
        <CardAction>
          <Button asChild variant="link" size="sm">
            <Link to="/ledger/statement">{t('Home_Card_Statement')}</Link>
          </Button>
        </CardAction>
      </CardHeader>
      <CardContent>
        <dl className="grid gap-4 sm:grid-cols-3">
          <Stat label={t('Home_Tile_Bank')} value={formatMoney(accounts.bankBalance, language)} />
          <Stat label={t('Home_Tile_Cash')} value={formatMoney(accounts.cashBalance, language)} />
          <Stat
            label={t('Home_Tile_PendingCollect')}
            value={formatMoney(accounts.pendingToCollect, language)}
          />
        </dl>
      </CardContent>
    </Card>
  )
}

function AdminCard({ admin }: { admin: NonNullable<HomeSummary['admin']> }) {
  const { t } = useTranslation(['common', 'email'])

  return (
    <Card>
      <CardHeader>
        <CardTitle>{t('email:Outbox_Title')}</CardTitle>
        <CardAction>
          <Button asChild variant="link" size="sm">
            <Link to="/settings/email">{t('email:Menu_Emails')}</Link>
          </Button>
        </CardAction>
      </CardHeader>
      <CardContent>
        <dl className="grid gap-4 sm:grid-cols-2">
          <Stat label={t('email:Outbox_Failed')} value={String(admin.failedEmails)} />
          <Stat label={t('email:Outbox_Pending')} value={String(admin.pendingEmails)} />
        </dl>
      </CardContent>
    </Card>
  )
}

/**
 * Inicio según el rol. El servidor devuelve solo los bloques que la sesión
 * puede ver, así que la página se limita a pintarlos. Quien tiene varios
 * roles recibe cada bloque una sola vez.
 */
export function HomePage() {
  const { t } = useTranslation('common')
  const me = useMe()
  const summary = useHomeSummary()

  const header = me.data ? (
    <div className="flex flex-col gap-1">
      <h1 className="text-2xl font-semibold tracking-tight">
        {t('Home_Greeting', { p0: me.data.displayName })}
      </h1>
      <p className="text-sm text-muted-foreground">{t('Welcome_Body')}</p>
    </div>
  ) : (
    <Skeleton className="h-9 w-64" />
  )

  if (!me.data) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <Skeleton className="h-32 w-full" />
      </div>
    )
  }

  if (summary.isPending) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <Skeleton className="h-32 w-full" />
        <Skeleton className="h-28 w-full" />
      </div>
    )
  }

  if (summary.isError || !summary.data) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <Card>
          <CardContent className="flex flex-col items-start gap-3">
            <p role="alert" className="text-sm text-destructive">
              {translateApiError(t, { code: errorCode(summary.error) })}
            </p>
            <Button onClick={() => void summary.refetch()} disabled={summary.isFetching}>
              {t('Common_Retry')}
            </Button>
          </CardContent>
        </Card>
      </div>
    )
  }

  const data = summary.data

  return (
    <div className="flex flex-col gap-6">
      {header}
      {data.member ? <MemberCard member={data.member} /> : null}
      {data.treasury ? <TreasuryCard treasury={data.treasury} /> : null}
      {data.secretary ? <SecretaryCard secretary={data.secretary} /> : null}
      {data.accounts ? <AccountsCard accounts={data.accounts} /> : null}
      {data.admin ? <AdminCard admin={data.admin} /> : null}
    </div>
  )
}
