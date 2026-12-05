import { useEffect, useState, type FormEvent } from 'react'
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
import { Badge } from '@/components/ui/badge'
import { useCan } from '@/app/permissions'
import {
  BankingError,
  BankingNav,
  BankingSelect,
  BankingSkeleton,
} from '@/features/banking/BankingUi'
import { useBankMovements } from '@/features/banking/api'
import { useBankingErrorMessage } from '@/features/banking/errors'
import { formatConcept, formatDate, formatMoney } from '@/features/banking/format'
import {
  MOVEMENT_KINDS,
  MOVEMENT_STATUSES,
  type BankMovement,
  type BankMovementKind,
  type BankTransactionStatus,
} from '@/features/banking/types'
import { SupportingDocumentsButton } from '@/features/ledger/SupportingDocumentsPanel'

const STATUS_LABEL_KEYS: Record<BankTransactionStatus, string> = {
  Unreviewed: 'Status_Unreviewed',
  Matched: 'Status_Matched',
  Categorized: 'Status_Categorized',
  NotAFee: 'Status_NotAFee',
  Ignored: 'Status_Ignored',
}

const KIND_LABEL_KEYS: Record<BankMovementKind, string> = {
  All: 'Kind_All',
  Income: 'Kind_Income',
  Expense: 'Kind_Expense',
}

function parseAccountId(value: string | null): number | undefined {
  const parsed = Number.parseInt(value ?? '', 10)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : undefined
}

function parsePage(value: string | null): number {
  const parsed = Number.parseInt(value ?? '1', 10)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : 1
}

function parseKind(value: string | null): BankMovementKind {
  return MOVEMENT_KINDS.includes(value as BankMovementKind)
    ? (value as BankMovementKind)
    : 'All'
}

function parseStatus(value: string | null): BankTransactionStatus | undefined {
  return value && MOVEMENT_STATUSES.includes(value as BankTransactionStatus)
    ? (value as BankTransactionStatus)
    : undefined
}

function coverage(movement: BankMovement, language: string): string {
  return movement.concepts.map((concept) => formatConcept(concept, language)).join(', ')
}

function AssignedTo({
  movement,
  language,
  accountId,
  canOperate,
}: {
  movement: BankMovement
  language: string
  accountId?: number
  canOperate: boolean
}) {
  const { t } = useTranslation('banking')
  const classifyHref = accountId
    ? `/ledger/classify?accountId=${accountId}`
    : '/ledger/classify'
  const reconcileHref = accountId
    ? `/banking/reconcile?accountId=${accountId}`
    : '/banking/reconcile'

  if (movement.status === 'Matched') {
    if (!movement.memberId) {
      return <Badge variant="secondary">{t('Assigned_MatchedFallback')}</Badge>
    }

    return (
      <div className="flex flex-col gap-1">
        <span className="font-medium">{movement.memberAlias ?? movement.memberName ?? t('Assigned_MatchedFallback')}</span>
        {movement.memberAlias ? (
          <span className="text-xs text-muted-foreground">{movement.memberName}</span>
        ) : null}
        {movement.concepts.length > 0 ? (
          <span className="text-xs text-muted-foreground">{coverage(movement, language)}</span>
        ) : null}
      </div>
    )
  }

  if (movement.status === 'Categorized') {
    return movement.categoryName ? (
      <Badge variant="outline">{movement.categoryName}</Badge>
    ) : (
      <span className="text-muted-foreground">—</span>
    )
  }

  if (movement.status === 'NotAFee') {
    return (
      <div className="flex flex-wrap items-center gap-2">
        <Badge variant="outline">{t('Status_NotAFee')}</Badge>
        {canOperate ? (
          <Link
            to={classifyHref}
            className="text-sm font-medium underline-offset-4 hover:underline"
          >
            {t('Reconcile_LinkClassify')}
          </Link>
        ) : null}
      </div>
    )
  }

  if (movement.status === 'Ignored') {
    return <Badge variant="secondary">{t('Assigned_Ignored')}</Badge>
  }

  if (!canOperate) {
    return <Badge variant="outline">{t('Status_Unreviewed')}</Badge>
  }

  return movement.amount > 0 ? (
    <Link
      to={reconcileHref}
      className="text-sm font-medium underline-offset-4 hover:underline"
    >
      {t('Action_Review')}
    </Link>
  ) : (
    <Link
      to={classifyHref}
      className="text-sm font-medium underline-offset-4 hover:underline"
    >
      {t('Reconcile_LinkClassify')}
    </Link>
  )
}

function Amount({ value, language }: { value: number; language: string }) {
  return (
    <span className={value < 0 ? 'tabular-nums text-destructive' : 'tabular-nums'}>
      {formatMoney(value, language)}
    </span>
  )
}

export function MovementsPage() {
  const { t, i18n } = useTranslation('banking')
  const [searchParams, setSearchParams] = useSearchParams()
  const language = i18n.language
  const errorMessage = useBankingErrorMessage()
  const can = useCan()
  const canOperate = can('treasury')

  const accountId = parseAccountId(searchParams.get('accountId'))
  const kind = parseKind(searchParams.get('kind'))
  const status = parseStatus(searchParams.get('status'))
  const search = searchParams.get('q') ?? ''
  const from = searchParams.get('from') ?? ''
  const to = searchParams.get('to') ?? ''
  const page = parsePage(searchParams.get('page'))

  const [searchText, setSearchText] = useState(search)
  const [kindValue, setKindValue] = useState<BankMovementKind>(kind)
  const [statusValue, setStatusValue] = useState<string>(status ?? '')
  const [fromValue, setFromValue] = useState(from)
  const [toValue, setToValue] = useState(to)

  const movements = useBankMovements({
    accountId,
    kind,
    status,
    search,
    from,
    to,
    page,
  })

  useEffect(() => {
    setSearchText(search)
    setKindValue(kind)
    setStatusValue(status ?? '')
    setFromValue(from)
    setToValue(to)
  }, [search, kind, status, from, to])

  function applyFilters(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const params = new URLSearchParams()
    if (accountId) {
      params.set('accountId', String(accountId))
    }
    if (kindValue !== 'All') {
      params.set('kind', kindValue)
    }
    if (statusValue) {
      params.set('status', statusValue)
    }
    if (searchText.trim()) {
      params.set('q', searchText.trim())
    }
    if (fromValue) {
      params.set('from', fromValue)
    }
    if (toValue) {
      params.set('to', toValue)
    }
    setSearchParams(params)
  }

  function changeAccount(value: string) {
    const params = new URLSearchParams(searchParams)
    if (value) {
      params.set('accountId', value)
    } else {
      params.delete('accountId')
    }
    params.delete('page')
    setSearchParams(params)
  }

  function clearFilters() {
    const params = new URLSearchParams()
    if (accountId) {
      params.set('accountId', String(accountId))
    }
    setSearchParams(params)
  }

  function goToPage(next: number) {
    const params = new URLSearchParams(searchParams)
    if (next > 1) {
      params.set('page', String(next))
    } else {
      params.delete('page')
    }
    setSearchParams(params)
  }

  const data = movements.data
  const accounts = data?.accounts ?? []
  const rows = data?.rows ?? []
  const selectedAccount = data?.accountId ?? accountId

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-1">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Movements_Title')}</h1>
      </div>

      <BankingNav />

      {movements.isPending ? <BankingSkeleton rows={6} /> : null}

      {movements.isError ? (
        <BankingError
          message={errorMessage(movements.error)}
          onRetry={() => void movements.refetch()}
        />
      ) : null}

      {data && accounts.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t('Movements_NoAccounts')}</p>
      ) : null}

      {data && accounts.length > 0 ? (
        <>
          <form onSubmit={applyFilters} className="flex flex-col gap-4">
            <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
              <BankingSelect
                id="movements-account"
                label={t('Filter_Account')}
                value={selectedAccount ? String(selectedAccount) : ''}
                onChange={changeAccount}
                options={accounts.map((account) => ({
                  value: String(account.id),
                  label: `${account.displayName} (${account.maskedIban})`,
                }))}
              />
              <BankingSelect
                id="movements-kind"
                label={t('Filter_Kind')}
                value={kindValue}
                onChange={(value) => setKindValue(value as BankMovementKind)}
                options={MOVEMENT_KINDS.map((value) => ({
                  value,
                  label: t(KIND_LABEL_KEYS[value]),
                }))}
              />
              <BankingSelect
                id="movements-status"
                label={t('Filter_Status')}
                value={statusValue}
                onChange={setStatusValue}
                options={[
                  { value: '', label: t('Status_All') },
                  ...MOVEMENT_STATUSES.map((value) => ({
                    value,
                    label: t(STATUS_LABEL_KEYS[value]),
                  })),
                ]}
              />
            </div>

            <div className="flex flex-col gap-2">
              <Label htmlFor="movements-search">{t('Filter_Search')}</Label>
              <Input
                id="movements-search"
                type="search"
                value={searchText}
                placeholder={t('Filter_SearchPlaceholder')}
                onChange={(event) => setSearchText(event.target.value)}
              />
            </div>

            <details className="rounded-md border border-border px-3 py-2" open={Boolean(from || to)}>
              <summary className="cursor-pointer text-sm font-medium">{t('Filter_More')}</summary>
              <div className="mt-3 grid gap-3 sm:grid-cols-2">
                <div className="flex flex-col gap-2">
                  <Label htmlFor="movements-from">{t('Filter_From')}</Label>
                  <Input
                    id="movements-from"
                    type="date"
                    value={fromValue}
                    onChange={(event) => setFromValue(event.target.value)}
                  />
                </div>
                <div className="flex flex-col gap-2">
                  <Label htmlFor="movements-to">{t('Filter_To')}</Label>
                  <Input
                    id="movements-to"
                    type="date"
                    value={toValue}
                    onChange={(event) => setToValue(event.target.value)}
                  />
                </div>
              </div>
            </details>

            <div className="flex flex-wrap gap-2">
              <Button type="submit">{t('Action_Filter')}</Button>
              {kind !== 'All' || status || search || from || to ? (
                <Button type="button" variant="outline" onClick={clearFilters}>
                  {t('Filter_Clear')}
                </Button>
              ) : null}
            </div>
          </form>

          {rows.length === 0 ? (
            <p className="text-sm text-muted-foreground">{t('Movements_Empty')}</p>
          ) : (
            <>
              <div className="hidden md:block">
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t('Column_BookingDate')}</TableHead>
                      <TableHead>{t('Column_Concept')}</TableHead>
                      <TableHead className="text-right">{t('Column_Amount')}</TableHead>
                      <TableHead className="text-right">{t('Column_Balance')}</TableHead>
                      <TableHead>{t('Column_AssignedTo')}</TableHead>
                      <TableHead>{t('Column_Documents')}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {rows.map((movement) => (
                      <TableRow key={movement.id}>
                        <TableCell className="align-top">
                          {formatDate(movement.bookingDate, language)}
                          {movement.valueDate !== movement.bookingDate ? (
                            <div className="text-xs text-muted-foreground">
                              {t('Column_ValueDate_Inline', {
                                p0: formatDate(movement.valueDate, language),
                              })}
                            </div>
                          ) : null}
                        </TableCell>
                        <TableCell className="align-top whitespace-normal">
                          <div>{movement.movement}</div>
                          {movement.details ? (
                            <div className="text-xs text-muted-foreground">{movement.details}</div>
                          ) : null}
                        </TableCell>
                        <TableCell className="text-right align-top">
                          <Amount value={movement.amount} language={language} />
                        </TableCell>
                        <TableCell className="text-right align-top tabular-nums">
                          {movement.balance === null
                            ? '—'
                            : formatMoney(movement.balance, language)}
                        </TableCell>
                        <TableCell className="align-top whitespace-normal">
                          <AssignedTo
                            movement={movement}
                            language={language}
                            accountId={selectedAccount ?? undefined}
                            canOperate={canOperate}
                          />
                        </TableCell>
                        <TableCell className="align-top">
                          <SupportingDocumentsButton
                            target={{ kind: 'bank', id: movement.id }}
                            count={movement.supportingDocumentCount}
                          />
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>

              <ul className="flex flex-col gap-3 md:hidden">
                {rows.map((movement) => (
                  <li key={movement.id}>
                    <Card className="py-4">
                      <CardContent className="flex flex-col gap-3 px-4">
                        <div className="flex items-start justify-between gap-3">
                          <div className="flex min-w-0 flex-col gap-1">
                            <span className="text-sm text-muted-foreground">
                              {formatDate(movement.bookingDate, language)}
                            </span>
                            <span className="font-medium break-words">{movement.movement}</span>
                            {movement.details ? (
                              <span className="text-sm text-muted-foreground break-words">
                                {movement.details}
                              </span>
                            ) : null}
                          </div>
                          <Amount value={movement.amount} language={language} />
                        </div>
                        <div className="flex flex-wrap items-center justify-between gap-2 text-sm">
                          <span className="text-muted-foreground">
                            {t('Column_Balance')}:{' '}
                            {movement.balance === null
                              ? '—'
                              : formatMoney(movement.balance, language)}
                          </span>
                          <AssignedTo
                            movement={movement}
                            language={language}
                            accountId={selectedAccount ?? undefined}
                            canOperate={canOperate}
                          />
                          <SupportingDocumentsButton
                            target={{ kind: 'bank', id: movement.id }}
                            count={movement.supportingDocumentCount}
                          />
                        </div>
                      </CardContent>
                    </Card>
                  </li>
                ))}
              </ul>

              <Card>
                <CardContent className="grid gap-4 px-4 py-4 sm:grid-cols-3">
                  <div className="flex flex-col gap-1">
                    <span className="text-sm text-muted-foreground">{t('Totals_Incomes')}</span>
                    <span className="text-lg font-semibold tabular-nums">
                      {formatMoney(data.totalIncomes, language)}
                    </span>
                  </div>
                  <div className="flex flex-col gap-1">
                    <span className="text-sm text-muted-foreground">{t('Totals_Expenses')}</span>
                    <span className="text-lg font-semibold tabular-nums">
                      {formatMoney(data.totalExpenses, language)}
                    </span>
                  </div>
                  <div className="flex flex-col gap-1">
                    <span className="text-sm text-muted-foreground">{t('Totals_Balance')}</span>
                    <span className="text-lg font-semibold tabular-nums">
                      {formatMoney(data.totalBalance, language)}
                    </span>
                  </div>
                </CardContent>
              </Card>

              {data.pageCount > 1 ? (
                <nav
                  className="flex items-center justify-between gap-2"
                  aria-label={t('Paging_Page', { p0: data.pageNumber, p1: data.pageCount })}
                >
                  <Button
                    type="button"
                    variant="outline"
                    disabled={data.pageNumber <= 1}
                    onClick={() => goToPage(data.pageNumber - 1)}
                  >
                    {t('Action_Previous')}
                  </Button>
                  <span className="text-sm text-muted-foreground">
                    {t('Paging_Page', { p0: data.pageNumber, p1: data.pageCount })}
                  </span>
                  <Button
                    type="button"
                    variant="outline"
                    disabled={data.pageNumber >= data.pageCount}
                    onClick={() => goToPage(data.pageNumber + 1)}
                  >
                    {t('Action_Next')}
                  </Button>
                </nav>
              ) : null}
            </>
          )}
        </>
      ) : null}

      {canOperate ? (
        <div className="flex flex-wrap gap-2">
          <Button asChild variant="secondary">
            <Link to="/banking/import">{t('Link_Import')}</Link>
          </Button>
          <Button asChild variant="outline">
            <Link to="/banking/reconcile">{t('Reconcile_Title')}</Link>
          </Button>
        </div>
      ) : null}
    </div>
  )
}
