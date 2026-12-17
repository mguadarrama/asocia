import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'

import { translateApiError } from '@/api/errors'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'
import {
  DownloadReceiptButton,
  ReceiptStatusBadge,
} from '@/features/fees/admin/Receipt'
import { formatDate, formatMoney, formatPeriod } from '@/features/fees/format'
import { errorCode, useMyFees, type FeeCharge } from '@/features/fees/useMyFees'

const STATUS_LABEL: Record<FeeCharge['status'], string> = {
  Pending: 'Status_Pending',
  PartiallyPaid: 'Status_PartiallyPaid',
  Paid: 'Status_Paid',
  Cancelled: 'Status_Cancelled',
}

/** Las pendientes primero (la más antigua antes) y después las pagadas y anuladas. */
function sortCharges(charges: FeeCharge[]): FeeCharge[] {
  function rank(charge: FeeCharge) {
    if (charge.status === 'Cancelled') {
      return 2
    }
    return charge.pending > 0 ? 0 : 1
  }

  return [...charges].sort((a, b) => {
    const byRank = rank(a) - rank(b)
    if (byRank !== 0) {
      return byRank
    }

    const dateOrder = a.dueDate.localeCompare(b.dueDate)
    return rank(a) === 0 ? dateOrder : -dateOrder
  })
}

function StatusBadge({ charge }: { charge: FeeCharge }) {
  const { t } = useTranslation('fees')
  const open = charge.status !== 'Cancelled' && charge.pending > 0

  const variant = charge.status === 'Cancelled'
    ? 'outline'
    : open && charge.overdue
      ? 'destructive'
      : open
        ? 'default'
        : 'secondary'

  return (
    <Badge variant={variant}>
      {t(STATUS_LABEL[charge.status])}
      {open && charge.overdue ? ` · ${t('Charges_Overdue')}` : null}
    </Badge>
  )
}

function MyFeesSkeleton() {
  return (
    <div className="flex flex-col gap-4" aria-hidden="true">
      <Skeleton className="h-24 w-full" />
      <Skeleton className="h-40 w-full" />
      <Skeleton className="h-40 w-full" />
    </div>
  )
}

export function MyFeesPage() {
  const { t, i18n } = useTranslation(['fees', 'common'])
  const { data, isPending, isError, error, isFetching, refetch } = useMyFees()
  const language = i18n.language

  const header = (
    <div className="flex flex-col gap-1">
      <h1 className="text-2xl font-semibold tracking-tight">{t('MyFees_Title')}</h1>
      <p className="text-sm text-muted-foreground">{t('MyFees_Subtitle')}</p>
    </div>
  )

  if (isPending) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <MyFeesSkeleton />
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

  if (data.rows.length === 0) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <Card>
          <CardHeader>
            <CardTitle>{t('MyFees_EmptyTitle')}</CardTitle>
          </CardHeader>
          <CardContent className="flex flex-col items-start gap-4">
            <p className="text-sm text-muted-foreground">{t('MyFees_Empty')}</p>
            <Button asChild variant="outline">
              <Link to="/">{t('Action_Back')}</Link>
            </Button>
          </CardContent>
        </Card>
      </div>
    )
  }

  const rows = sortCharges(data.rows)
  const pendingCount = rows.filter(
    (charge) => charge.status !== 'Cancelled' && charge.pending > 0,
  ).length

  return (
    <div className="flex flex-col gap-6">
      {header}

      <Card>
        <CardContent className="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
          <div className="flex flex-col gap-1">
            <span className="text-sm text-muted-foreground">{t('MyFees_TotalPending')}</span>
            <span className="text-3xl font-semibold tabular-nums">
              {formatMoney(data.totalPending, language)}
            </span>
          </div>
          {pendingCount > 0 ? (
            <Badge variant="default">{t('MyFees_PendingCount', { count: pendingCount })}</Badge>
          ) : (
            <Badge variant="secondary">{t('MyFees_UpToDate')}</Badge>
          )}
        </CardContent>
      </Card>

      <div className="hidden md:block">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>{t('MyFees_Column_Period')}</TableHead>
              <TableHead>{t('Charges_Column_Concept')}</TableHead>
              <TableHead className="text-right">{t('Charges_Column_Amount')}</TableHead>
              <TableHead className="text-right">{t('Charges_Column_Paid')}</TableHead>
              <TableHead className="text-right">{t('Charges_Column_Pending')}</TableHead>
              <TableHead>{t('Charges_Column_DueDate')}</TableHead>
              <TableHead>{t('Charges_Column_Status')}</TableHead>
              <TableHead>{t('Receipt_Title')}</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {rows.map((charge) => (
              <TableRow key={charge.id}>
                <TableCell>
                  {formatPeriod(charge.periodStart, charge.periodEnd, language) || (
                    <span className="text-muted-foreground">{t('MyFees_NoPeriod')}</span>
                  )}
                </TableCell>
                <TableCell>{charge.concept}</TableCell>
                <TableCell className="text-right tabular-nums">
                  {formatMoney(charge.amount, language)}
                </TableCell>
                <TableCell className="text-right tabular-nums">
                  {formatMoney(charge.paid, language)}
                </TableCell>
                <TableCell className="text-right tabular-nums">
                  {formatMoney(charge.pending, language)}
                </TableCell>
                <TableCell>{formatDate(charge.dueDate, language)}</TableCell>
                <TableCell>
                  <StatusBadge charge={charge} />
                </TableCell>
                <TableCell>
                  {charge.receipt ? (
                    <span className="flex flex-col items-start gap-1">
                      <ReceiptStatusBadge receipt={charge.receipt} />
                      <DownloadReceiptButton receipt={charge.receipt} />
                    </span>
                  ) : null}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </div>

      <ul className="flex flex-col gap-3 md:hidden">
        {rows.map((charge) => (
          <li key={charge.id}>
            <Card className="py-4">
              <CardContent className="flex flex-col gap-3 px-4">
                <div className="flex flex-wrap items-start justify-between gap-2">
                  <div className="flex min-w-0 flex-col gap-0.5">
                    <span className="font-medium break-words">{charge.concept}</span>
                    <span className="text-sm text-muted-foreground">
                      {formatPeriod(charge.periodStart, charge.periodEnd, language) ||
                        t('MyFees_NoPeriod')}
                    </span>
                  </div>
                  <StatusBadge charge={charge} />
                </div>
                <dl className="grid grid-cols-2 gap-x-4 gap-y-2 text-sm">
                  <div className="flex flex-col">
                    <dt className="text-muted-foreground">{t('Charges_Column_Amount')}</dt>
                    <dd className="tabular-nums">{formatMoney(charge.amount, language)}</dd>
                  </div>
                  <div className="flex flex-col">
                    <dt className="text-muted-foreground">{t('Charges_Column_Paid')}</dt>
                    <dd className="tabular-nums">{formatMoney(charge.paid, language)}</dd>
                  </div>
                  <div className="flex flex-col">
                    <dt className="text-muted-foreground">{t('Charges_Column_Pending')}</dt>
                    <dd className="tabular-nums">{formatMoney(charge.pending, language)}</dd>
                  </div>
                  <div className="flex flex-col">
                    <dt className="text-muted-foreground">{t('Charges_Column_DueDate')}</dt>
                    <dd>{formatDate(charge.dueDate, language)}</dd>
                  </div>
                </dl>
                {charge.receipt ? (
                  <div className="flex flex-col items-start gap-2">
                    <ReceiptStatusBadge receipt={charge.receipt} />
                    <DownloadReceiptButton receipt={charge.receipt} />
                  </div>
                ) : null}
              </CardContent>
            </Card>
          </li>
        ))}
      </ul>
    </div>
  )
}
