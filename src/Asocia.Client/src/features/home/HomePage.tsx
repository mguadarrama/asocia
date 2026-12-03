import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'

import { useMe, type Role } from '@/api/me'
import { translateApiError } from '@/api/errors'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardAction, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { formatMoney } from '@/features/fees/format'
import { errorCode, useMyFees } from '@/features/fees/useMyFees'

type QuickLink = {
  to: string
  labelKey: string
}

type QuickGroup = {
  titleKey: string
  roles: Role[]
  links: QuickLink[]
}

/**
 * Accesos directos de la Junta. Todas las pantallas existen ya en React, así
 * que son rutas internas de la app y se navegan con el router.
 */
const QUICK_GROUPS: QuickGroup[] = [
  {
    titleKey: 'common:Nav_Group_Treasury',
    roles: ['Treasurer', 'President', 'Admin'],
    links: [
      { to: '/banking/import', labelKey: 'banking:Import_Title' },
      { to: '/banking/reconcile', labelKey: 'banking:Reconcile_Title' },
      { to: '/fees/charges', labelKey: 'fees:Charges_Index_Title' },
      { to: '/ledger/classify', labelKey: 'ledger:Link_Classify' },
      { to: '/ledger/cash', labelKey: 'ledger:Link_Cash' },
      { to: '/fees/types', labelKey: 'fees:Types_Title' },
    ],
  },
  {
    titleKey: 'members:Nav_Members',
    roles: ['Treasurer', 'Secretary', 'President', 'Admin'],
    links: [
      { to: '/members', labelKey: 'members:Nav_Members' },
      { to: '/ledger/statement', labelKey: 'ledger:Link_Statement' },
    ],
  },
  {
    titleKey: 'common:Nav_Group_Settings',
    roles: ['Admin'],
    links: [
      { to: '/settings', labelKey: 'settings:Nav_Settings' },
      { to: '/settings/roles', labelKey: 'settings:Nav_Roles' },
      { to: '/settings/privacy', labelKey: 'settings:Nav_Privacy' },
      { to: '/settings/email', labelKey: 'email:Menu_Emails' },
    ],
  },
]

function visibleGroups(roles: Role[]): QuickGroup[] {
  return QUICK_GROUPS.filter((group) => group.roles.some((role) => roles.includes(role)))
}

export function HomePage() {
  const { t, i18n } = useTranslation(['common', 'fees'])
  const me = useMe()
  const fees = useMyFees()

  if (!me.data) {
    return (
      <div className="flex flex-col gap-6">
        <Skeleton className="h-9 w-64" />
        <Skeleton className="h-32 w-full" />
      </div>
    )
  }

  const groups = visibleGroups(me.data.roles)
  const pendingCount =
    fees.data?.rows.filter(
      (charge) => charge.status !== 'Cancelled' && charge.pending > 0,
    ).length ?? 0

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-1">
        <h1 className="text-2xl font-semibold tracking-tight">
          {t('Home_Greeting', { p0: me.data.displayName })}
        </h1>
        <p className="text-sm text-muted-foreground">{t('Welcome_Body')}</p>
      </div>

      {!me.data.isSystemAccount ? (
        <Card>
          <CardHeader>
            <CardTitle>{t('Home_MyFees_Title')}</CardTitle>
            <CardAction>
              <Button asChild variant="link" size="sm">
                <Link to="/my-fees">{t('Home_MyFees_Link')}</Link>
              </Button>
            </CardAction>
          </CardHeader>
          <CardContent>
            {fees.isPending ? (
              <div className="flex flex-col gap-2" aria-hidden="true">
                <Skeleton className="h-8 w-32" />
                <Skeleton className="h-4 w-48" />
              </div>
            ) : fees.isError || !fees.data ? (
              <div className="flex flex-col items-start gap-3">
                <p role="alert" className="text-sm text-destructive">
                  {translateApiError(t, { code: errorCode(fees.error) })}
                </p>
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => void fees.refetch()}
                  disabled={fees.isFetching}
                >
                  {t('Common_Retry')}
                </Button>
              </div>
            ) : (
              <div className="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
                <div className="flex flex-col gap-1">
                  <span className="text-sm text-muted-foreground">
                    {t('Home_MyFees_Pending')}
                  </span>
                  <span className="text-2xl font-semibold tabular-nums">
                    {formatMoney(fees.data.totalPending, i18n.language)}
                  </span>
                </div>
                {fees.data.rows.length === 0 ? (
                  <span className="text-sm text-muted-foreground">{t('Home_MyFees_None')}</span>
                ) : pendingCount > 0 ? (
                  <Badge>{t('Home_MyFees_Count', { count: pendingCount })}</Badge>
                ) : (
                  <Badge variant="secondary">{t('Home_MyFees_UpToDate')}</Badge>
                )}
              </div>
            )}
          </CardContent>
        </Card>
      ) : null}

      {groups.length > 0 ? (
        <nav aria-label={t('Home_QuickLinks')} className="flex flex-col gap-5">
          {groups.map((group) => (
            <section key={group.titleKey} className="flex flex-col gap-2">
              <h2 className="text-sm font-semibold text-muted-foreground">{t(group.titleKey)}</h2>
              <ul className="grid gap-2 sm:grid-cols-2">
                {group.links.map((link) => (
                  <li key={link.to}>
                    <Button
                      asChild
                      variant="outline"
                      className="h-auto w-full justify-start py-2 text-left whitespace-normal"
                    >
                      <Link to={link.to}>{t(link.labelKey)}</Link>
                    </Button>
                  </li>
                ))}
              </ul>
            </section>
          ))}
        </nav>
      ) : null}
    </div>
  )
}
