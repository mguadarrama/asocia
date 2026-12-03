import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useSearchParams } from 'react-router'

import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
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
  NativeSelect,
  PageHeader,
  PageSkeleton,
} from '@/features/fees/admin/components'
import { useFeeCharges, type ChargeFilters } from '@/features/fees/admin/api'
import { formatConcept } from '@/features/fees/admin/format'
import { numberParam } from '@/features/fees/admin/params'
import { formatDate, formatMoney } from '@/features/fees/format'
import { useEnsureDueCharges } from '@/features/fees/useEnsureDueCharges'

const STATUSES = ['open', 'pending', 'partial', 'paid', 'overdue', 'cancelled', 'all'] as const

function filtersFrom(searchParams: URLSearchParams): ChargeFilters {
  return {
    status: searchParams.get('status') ?? 'open',
    feeTypeId: numberParam(searchParams.get('feeTypeId')),
    year: numberParam(searchParams.get('year')),
    member: searchParams.get('member')?.trim() || undefined,
  }
}

export function FeeChargesPage() {
  const { t, i18n } = useTranslation(['fees', 'common'])
  const [searchParams, setSearchParams] = useSearchParams()
  const filters = filtersFrom(searchParams)
  const can = useCan()
  const canOperate = can('treasury')

  useEnsureDueCharges()
  const charges = useFeeCharges(filters)

  const [draft, setDraft] = useState({
    status: filters.status,
    feeTypeId: filters.feeTypeId ? String(filters.feeTypeId) : '',
    year: filters.year ? String(filters.year) : '',
    member: filters.member ?? '',
  })

  const exportQuery = new URLSearchParams()
  exportQuery.set('status', filters.status)
  if (filters.feeTypeId !== undefined) {
    exportQuery.set('feeTypeId', String(filters.feeTypeId))
  }
  if (filters.year !== undefined) {
    exportQuery.set('year', String(filters.year))
  }
  if (filters.member) {
    exportQuery.set('member', filters.member)
  }
  const exportHref = `/api/v1/fee-charges/export?${exportQuery.toString()}`

  const header = (
    <PageHeader
      title={t('Charges_Index_Title')}
      description={t('Charges_Index_Subtitle')}
      actions={
        canOperate ? (
          <>
            <Button asChild>
              <Link to="/fees/charges/generate">{t('Action_Generate')}</Link>
            </Button>
            <Button asChild variant="outline">
              <Link to="/fees/charges/new">{t('Action_CreateSingle')}</Link>
            </Button>
            <Button asChild variant="outline">
              <a href={exportHref}>{t('Action_Export')}</a>
            </Button>
          </>
        ) : undefined
      }
    />
  )

  function applyFilters(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const next = new URLSearchParams()
    if (draft.status) {
      next.set('status', draft.status)
    }
    if (draft.feeTypeId) {
      next.set('feeTypeId', draft.feeTypeId)
    }
    if (draft.year) {
      next.set('year', draft.year)
    }
    if (draft.member.trim()) {
      next.set('member', draft.member.trim())
    }
    setSearchParams(next)
  }

  if (charges.isPending) {
    return (
      <div className="flex flex-col gap-6">
        {header}
        <PageSkeleton />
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

  const { rows, feeTypes, totals, status } = charges.data

  return (
    <div className="flex flex-col gap-6">
      {header}

      <Card>
        <CardContent>
          <form
            onSubmit={applyFilters}
            className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4 lg:items-end"
          >
            <div className="flex flex-col gap-1.5">
              <Label htmlFor="filter-status">{t('Charges_Filter_Status')}</Label>
              <NativeSelect
                id="filter-status"
                value={draft.status || status}
                onChange={(event) => setDraft({ ...draft, status: event.target.value })}
              >
                {STATUSES.map((value) => (
                  <option key={value} value={value}>
                    {t(`Charges_Filter_${value.charAt(0).toUpperCase()}${value.slice(1)}`)}
                  </option>
                ))}
              </NativeSelect>
            </div>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="filter-type">{t('Charges_Filter_Type')}</Label>
              <NativeSelect
                id="filter-type"
                value={draft.feeTypeId}
                onChange={(event) => setDraft({ ...draft, feeTypeId: event.target.value })}
              >
                <option value="">{t('Charges_Filter_AllTypes')}</option>
                {feeTypes.map((feeType) => (
                  <option key={feeType.id} value={String(feeType.id)}>
                    {feeType.name}
                  </option>
                ))}
              </NativeSelect>
            </div>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="filter-year">{t('Charges_Filter_Year')}</Label>
              <Input
                id="filter-year"
                type="number"
                min={2000}
                max={2100}
                value={draft.year}
                onChange={(event) => setDraft({ ...draft, year: event.target.value })}
              />
            </div>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="filter-member">{t('Charges_Filter_Member')}</Label>
              <div className="flex gap-2">
                <Input
                  id="filter-member"
                  type="search"
                  value={draft.member}
                  onChange={(event) => setDraft({ ...draft, member: event.target.value })}
                />
                <Button type="submit">{t('Charges_Filter_Button')}</Button>
              </div>
            </div>
          </form>
        </CardContent>
      </Card>

      <p className="text-sm text-muted-foreground">
        {t('Charges_Totals', {
          p0: totals.count,
          p1: formatMoney(totals.amount, i18n.language),
          p2: formatMoney(totals.paid, i18n.language),
          p3: formatMoney(totals.pending, i18n.language),
        })}
      </p>

      {rows.length === 0 ? (
        <EmptyState title={t('Charges_Empty')}>
          {canOperate ? (
            <Button asChild variant="outline">
              <Link to="/fees/charges/new">{t('Action_CreateSingle')}</Link>
            </Button>
          ) : null}
        </EmptyState>
      ) : (
        <>
          <div className="hidden md:block">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t('Charges_Column_Member')}</TableHead>
                  <TableHead>{t('Charges_Column_Concept')}</TableHead>
                  <TableHead className="text-right">{t('Charges_Column_Amount')}</TableHead>
                  <TableHead className="text-right">{t('Charges_Column_Paid')}</TableHead>
                  <TableHead className="text-right">{t('Charges_Column_Pending')}</TableHead>
                  <TableHead>{t('Charges_Column_DueDate')}</TableHead>
                  <TableHead>{t('Charges_Column_Status')}</TableHead>
                  <TableHead>{t('Charges_Column_Actions')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {rows.map((charge) => (
                  <TableRow key={charge.id}>
                    <TableCell>
                      <Link
                        to={`/fees/members/${charge.memberId}`}
                        className="underline-offset-4 hover:underline"
                      >
                        {charge.memberName}
                        {charge.memberNumber !== null ? ` (${charge.memberNumber})` : ''}
                      </Link>
                    </TableCell>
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
                      <div className="flex min-w-0 flex-col gap-0.5">
                        <Link
                          to={`/fees/members/${charge.memberId}`}
                          className="font-medium underline-offset-4 hover:underline"
                        >
                          {charge.memberName}
                        </Link>
                        <span className="text-sm break-words text-muted-foreground">
                          {formatConcept(charge.concept, i18n.language)}
                        </span>
                      </div>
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
    </div>
  )
}
