import { useTranslation } from 'react-i18next'
import { Link, useParams } from 'react-router'

import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table'
import { useCan } from '@/app/permissions'
import {
  Amount,
  ChargeStatusBadge,
  EmptyState,
  ErrorState,
  PageHeader,
  PageSkeleton,
} from '@/features/fees/admin/components'
import {
  AnnulReceiptButton,
  DownloadReceiptButton,
  ReceiptStatusBadge,
} from '@/features/fees/admin/Receipt'
import { useMemberCharges } from '@/features/fees/admin/api'
import { formatConcept } from '@/features/fees/admin/format'
import { formatDate, formatMoney } from '@/features/fees/format'

export function MemberChargesPage() {
  const { t, i18n } = useTranslation(['fees', 'common'])
  const params = useParams()
  const memberId = params.memberId && /^\d+$/.test(params.memberId) ? Number(params.memberId) : null
  const can = useCan()
  const canOperate = can('treasury')
  const charges = useMemberCharges(memberId)

  const header = <PageHeader title={t('ByMember_Title')} />

  if (memberId === null) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <EmptyState title={t('errors.fees.member_not_found', { ns: 'common' })} />
      </div>
    )
  }

  if (charges.isPending) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <PageSkeleton rows={2} />
      </div>
    )
  }

  if (charges.isError || !charges.data) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <ErrorState
          error={charges.error}
          onRetry={() => void charges.refetch()}
          retrying={charges.isFetching}
        />
      </div>
    )
  }

  const { memberName, memberNumber, rows, totalPending } = charges.data
  const memberLabel = memberNumber !== null ? `${memberName} (${memberNumber})` : memberName

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t('ByMember_Title')}
        description={t('ByMember_Subtitle', { p0: memberLabel })}
        actions={
          <Button asChild variant="outline">
            <Link to="/fees/charges">{t('Action_Back')}</Link>
          </Button>
        }
      />

      {rows.length === 0 ? (
        <EmptyState title={t('Charges_Empty')} />
      ) : (
        <>
          <div className="hidden md:block">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t('Charges_Column_Concept')}</TableHead>
                  <TableHead className="text-right">{t('Charges_Column_Amount')}</TableHead>
                  <TableHead className="text-right">{t('Charges_Column_Paid')}</TableHead>
                  <TableHead className="text-right">{t('Charges_Column_Pending')}</TableHead>
                  <TableHead>{t('Charges_Column_DueDate')}</TableHead>
                  <TableHead>{t('Charges_Column_Status')}</TableHead>
                  <TableHead>{t('Receipt_Title')}</TableHead>
                  <TableHead>{t('Charges_Column_Actions')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {rows.map((charge) => (
                  <TableRow key={charge.id}>
                    <TableCell>{formatConcept(charge.concept, i18n.language)}</TableCell>
                    <TableCell className="text-right">
                      <Amount value={charge.amount} />
                    </TableCell>
                    <TableCell className="text-right">
                      <Amount value={charge.paid} />
                    </TableCell>
                    <TableCell className="text-right">
                      <Amount value={charge.pending} />
                    </TableCell>
                    <TableCell>{formatDate(charge.dueDate, i18n.language)}</TableCell>
                    <TableCell>
                      <ChargeStatusBadge status={charge.status} overdue={charge.overdue} />
                    </TableCell>
                    <TableCell>
                      {charge.receipt ? (
                        <span className="flex flex-col items-start gap-1">
                          <ReceiptStatusBadge receipt={charge.receipt} />
                          <span className="flex flex-wrap gap-1">
                            <DownloadReceiptButton receipt={charge.receipt} />
                            {canOperate ? (
                              <AnnulReceiptButton receipt={charge.receipt} />
                            ) : null}
                          </span>
                        </span>
                      ) : charge.status === 'Paid' ? (
                        <span className="text-sm text-muted-foreground">
                          {t('Receipt_None')}
                        </span>
                      ) : null}
                    </TableCell>
                    <TableCell>
                      <Button asChild variant="outline" size="sm">
                        <Link to={`/fees/charges/${charge.id}`}>{t('Action_Details')}</Link>
                      </Button>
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
                      <span className="font-medium break-words">
                        {formatConcept(charge.concept, i18n.language)}
                      </span>
                      <ChargeStatusBadge status={charge.status} overdue={charge.overdue} />
                    </div>
                    <dl className="grid grid-cols-2 gap-x-4 gap-y-2 text-sm">
                      <div className="flex flex-col">
                        <dt className="text-muted-foreground">{t('Charges_Column_Amount')}</dt>
                        <dd>
                          <Amount value={charge.amount} />
                        </dd>
                      </div>
                      <div className="flex flex-col">
                        <dt className="text-muted-foreground">{t('Charges_Column_Pending')}</dt>
                        <dd>
                          <Amount value={charge.pending} />
                        </dd>
                      </div>
                      <div className="flex flex-col">
                        <dt className="text-muted-foreground">{t('Charges_Column_DueDate')}</dt>
                        <dd>{formatDate(charge.dueDate, i18n.language)}</dd>
                      </div>
                    </dl>
                    {charge.receipt ? (
                      <div className="flex flex-col items-start gap-2">
                        <ReceiptStatusBadge receipt={charge.receipt} />
                        <span className="flex flex-wrap gap-1">
                          <DownloadReceiptButton receipt={charge.receipt} />
                          {canOperate ? (
                            <AnnulReceiptButton receipt={charge.receipt} />
                          ) : null}
                        </span>
                      </div>
                    ) : charge.status === 'Paid' ? (
                      <p className="text-sm text-muted-foreground">{t('Receipt_None')}</p>
                    ) : null}
                    <Button asChild variant="outline" size="sm" className="self-start">
                      <Link to={`/fees/charges/${charge.id}`}>{t('Action_Details')}</Link>
                    </Button>
                  </CardContent>
                </Card>
              </li>
            ))}
          </ul>
        </>
      )}

      <p className="text-sm text-muted-foreground">
        {t('RecordPayment_Pending', {
          p0: formatMoney(totalPending, i18n.language),
        })}
      </p>
    </div>
  )
}
