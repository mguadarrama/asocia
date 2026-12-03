import { useEffect, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { useSearchParams } from 'react-router'

import { usePublicSettings } from '@/api/settings'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import {
  Amount,
  LedgerError,
  LedgerField,
  LedgerNav,
  LedgerSkeleton,
} from '@/features/ledger/LedgerUi'
import { useAccountStatement, type StatementFilters } from '@/features/ledger/api'
import { useLedgerErrorMessage } from '@/features/ledger/errors'
import { formatDate, formatMonth, todayISO } from '@/features/ledger/format'
import type {
  AccountStatement,
  StatementCategoryTotal,
  StatementMonthDetail,
} from '@/features/ledger/types'

function categoryLabel(total: StatementCategoryTotal, t: (key: string) => string): string {
  if (total.kind === 'MemberFees') {
    return t('Statement_Categories_MemberFees')
  }

  if (total.kind === 'Unclassified') {
    return t('Statement_Categories_Unclassified')
  }

  return total.name ?? ''
}

function BalanceTable({
  title,
  rows,
  opening,
  closing,
}: {
  title: string
  rows: AccountStatement['bankBalances']
  opening: number
  closing: number
}) {
  const { t } = useTranslation('ledger')

  return (
    <Card className="print:break-inside-avoid print:border-0 print:shadow-none">
      <CardContent className="flex flex-col gap-2 px-4 py-4">
        <h2 className="font-medium">{title}</h2>
        <div className="w-full overflow-x-auto">
          <table className="w-full text-sm">
            <thead>
              <tr className="border-b border-border text-left">
                <th className="px-2 py-2 font-medium">{t('Statement_Balances_Account')}</th>
                <th className="px-2 py-2 text-right font-medium">
                  {t('Statement_Balances_Opening')}
                </th>
                <th className="px-2 py-2 text-right font-medium">
                  {t('Statement_Balances_Closing')}
                </th>
              </tr>
            </thead>
            <tbody>
              {rows.map((account) => (
                <tr key={account.name} className="border-b border-border last:border-0">
                  <td className="px-2 py-2">{account.name}</td>
                  <td className="px-2 py-2 text-right">
                    <Amount value={account.opening} />
                  </td>
                  <td className="px-2 py-2 text-right">
                    <Amount value={account.closing} />
                  </td>
                </tr>
              ))}
            </tbody>
            <tfoot>
              <tr>
                <th scope="row" className="px-2 py-2 text-left font-medium">
                  {t('Statement_Balances_TotalRow')}
                </th>
                <td className="px-2 py-2 text-right">
                  <Amount value={opening} />
                </td>
                <td className="px-2 py-2 text-right">
                  <Amount value={closing} />
                </td>
              </tr>
            </tfoot>
          </table>
        </div>
      </CardContent>
    </Card>
  )
}

function CategoryTotals({
  title,
  totals,
  total,
}: {
  title: string
  totals: StatementCategoryTotal[]
  total: number
}) {
  const { t } = useTranslation('ledger')

  return (
    <Card className="print:break-inside-avoid print:border-0 print:shadow-none">
      <CardContent className="flex flex-col gap-2 px-4 py-4">
        <h2 className="font-medium">{title}</h2>
        {totals.length === 0 ? (
          <p className="text-sm text-muted-foreground">{t('Statement_Categories_Empty')}</p>
        ) : (
          <div className="w-full overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="border-b border-border text-left">
                  <th className="px-2 py-2 font-medium">{t('Statement_Categories_Category')}</th>
                  <th className="px-2 py-2 text-right font-medium">
                    {t('Statement_Categories_Amount')}
                  </th>
                </tr>
              </thead>
              <tbody>
                {totals.map((item) => (
                  <tr key={`${item.kind}-${item.name ?? ''}`} className="border-b border-border last:border-0">
                    <td className="px-2 py-2">{categoryLabel(item, t)}</td>
                    <td className="px-2 py-2 text-right">
                      <Amount value={item.amount} />
                    </td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                <tr>
                  <th scope="row" className="px-2 py-2 text-left font-medium">
                    {t('Statement_Monthly_Total')}
                  </th>
                  <td className="px-2 py-2 text-right">
                    <Amount value={total} />
                  </td>
                </tr>
              </tfoot>
            </table>
          </div>
        )}
      </CardContent>
    </Card>
  )
}

function MonthDetails({ detail }: { detail: StatementMonthDetail }) {
  const { t, i18n } = useTranslation('ledger')
  const empty = detail.bankMovements.length === 0 && detail.cashMovements.length === 0

  return (
    <section className="border-t border-border pt-4 first:border-t-0 first:pt-0">
      <h3 className="font-medium">{formatMonth(detail.month, i18n.language)}</h3>
      <details className="mt-2 rounded-md border border-border px-3 py-2" data-print="true">
        <summary className="cursor-pointer text-sm font-medium">
          {t('Statement_Details_Open')}
        </summary>

        <div className="mt-3 flex flex-col gap-4">
          {empty ? (
            <p className="text-sm text-muted-foreground">{t('Statement_Details_Empty')}</p>
          ) : null}

          {detail.bankMovements.length > 0 ? (
            <div>
              <h4 className="mb-2 text-sm font-medium">{t('Statement_Details_Bank')}</h4>
              <div className="w-full overflow-x-auto">
                <table className="w-full text-sm">
                  <thead>
                    <tr className="border-b border-border text-left">
                      <th className="px-2 py-2 font-medium">{t('Statement_Details_Date')}</th>
                      <th className="px-2 py-2 font-medium">{t('Statement_Details_Movement')}</th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Statement_Details_Amount')}
                      </th>
                      <th className="px-2 py-2 font-medium">{t('Statement_Details_AssignedTo')}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {detail.bankMovements.map((row, index) => (
                      <tr key={`${row.date}-${index}`} className="border-b border-border last:border-0">
                        <td className="px-2 py-2 whitespace-nowrap">
                          {formatDate(row.date, i18n.language)}
                        </td>
                        <td className="px-2 py-2">
                          <div className="flex flex-col">
                            <span>{row.movement}</span>
                            {row.details ? (
                              <span className="text-xs text-muted-foreground">{row.details}</span>
                            ) : null}
                          </div>
                        </td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={row.amount} />
                        </td>
                        <td className="px-2 py-2">
                          {row.memberFullName ? (
                            <div className="flex flex-col">
                              <span>{row.memberAlias ?? row.memberFullName}</span>
                              {row.memberAlias ? (
                                <span className="text-xs text-muted-foreground">
                                  {row.memberFullName}
                                </span>
                              ) : null}
                              {row.concepts.length > 0 ? (
                                <span className="text-xs text-muted-foreground">
                                  {row.concepts
                                    .map((concept) => formatMonth(concept, i18n.language))
                                    .join(', ')}
                                </span>
                              ) : null}
                            </div>
                          ) : row.categoryName ? (
                            <span>{row.categoryName}</span>
                          ) : (
                            <span className="text-muted-foreground">—</span>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          ) : null}

          {detail.cashMovements.length > 0 ? (
            <div>
              <h4 className="mb-2 text-sm font-medium">{t('Statement_Details_Cash')}</h4>
              <div className="w-full overflow-x-auto">
                <table className="w-full text-sm">
                  <thead>
                    <tr className="border-b border-border text-left">
                      <th className="px-2 py-2 font-medium">{t('Statement_Details_Date')}</th>
                      <th className="px-2 py-2 font-medium">{t('Statement_Details_Description')}</th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Statement_Details_Amount')}
                      </th>
                      <th className="px-2 py-2 font-medium">
                        {t('Statement_Details_CategoryOrMember')}
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {detail.cashMovements.map((row, index) => (
                      <tr key={`${row.date}-${index}`} className="border-b border-border last:border-0">
                        <td className="px-2 py-2 whitespace-nowrap">
                          {formatDate(row.date, i18n.language)}
                        </td>
                        <td className="px-2 py-2">{row.description}</td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={row.amount} />
                        </td>
                        <td className="px-2 py-2">
                          {row.memberName ? (
                            <div className="flex flex-col">
                              <span>{row.memberName}</span>
                              <span className="text-xs text-muted-foreground">
                                {t('Statement_Details_MemberFee')}
                              </span>
                            </div>
                          ) : (
                            (row.categoryName ?? <span className="text-muted-foreground">—</span>)
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          ) : null}
        </div>
      </details>
    </section>
  )
}

export function StatementPage() {
  const { t, i18n } = useTranslation('ledger')
  const [searchParams, setSearchParams] = useSearchParams()
  const errorMessage = useLedgerErrorMessage()
  const settings = usePublicSettings()

  const filters: StatementFilters = {
    from: searchParams.get('from') ?? undefined,
    to: searchParams.get('to') ?? undefined,
    range: (searchParams.get('range') as StatementFilters['range']) ?? undefined,
  }

  const statement = useAccountStatement(filters)
  const [from, setFrom] = useState(filters.from ?? '')
  const [to, setTo] = useState(filters.to ?? '')

  useEffect(() => {
    if (statement.data) {
      setFrom(statement.data.from)
      setTo(statement.data.to)
    }
  }, [statement.data])

  function applyFilters(next: StatementFilters) {
    const params = new URLSearchParams()
    if (next.from) params.set('from', next.from)
    if (next.to) params.set('to', next.to)
    if (next.range) params.set('range', next.range)
    setSearchParams(params)
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    applyFilters({ from: from || undefined, to: to || undefined })
  }

  function printReport() {
    const details = document.querySelectorAll<HTMLDetailsElement>('details[data-print]')
    details.forEach((detail) => {
      detail.open = true
    })
    window.print()
  }

  const data = statement.data
  const sum = (select: (month: NonNullable<typeof data>['months'][number]) => number) =>
    data?.months.reduce((total, month) => total + select(month), 0) ?? 0

  const totalBankIncomes = sum((month) => month.bankIncomes)
  const totalBankExpenses = sum((month) => month.bankExpenses)
  const totalBankTransfers = sum((month) => month.bankTransfers)
  const totalCashIncomes = sum((month) => month.cashIncomes)
  const totalCashExpenses = sum((month) => month.cashExpenses)
  const totalCashTransfers = sum((month) => month.cashTransfers)
  const totalIncomeTotals = data?.incomeTotals.reduce((total, item) => total + item.amount, 0) ?? 0
  const totalExpenseTotals = data?.expenseTotals.reduce((total, item) => total + item.amount, 0) ?? 0

  return (
    <div className="flex flex-col gap-6 print:gap-3">
      <LedgerNav />

      <header className="flex flex-col gap-1">
        {settings.data?.associationName ? (
          <p className="text-sm text-muted-foreground">{settings.data.associationName}</p>
        ) : null}
        <h1 className="text-2xl font-semibold tracking-tight">{t('Statement_Title')}</h1>
        {data ? (
          <p className="text-sm text-muted-foreground">
            {t('Statement_Period', {
              p0: formatDate(data.from, i18n.language),
              p1: formatDate(data.to, i18n.language),
            })}
          </p>
        ) : null}
      </header>

      <Card className="print:hidden">
        <CardContent className="px-4 py-4">
          <form className="flex flex-col gap-4" onSubmit={handleSubmit}>
            <div className="grid gap-4 sm:grid-cols-2">
              <LedgerField id="statement-from" label={t('Statement_Filter_From')}>
                <Input
                  id="statement-from"
                  type="date"
                  value={from}
                  onChange={(event) => setFrom(event.target.value)}
                />
              </LedgerField>
              <LedgerField id="statement-to" label={t('Statement_Filter_To')}>
                <Input
                  id="statement-to"
                  type="date"
                  value={to}
                  onChange={(event) => setTo(event.target.value)}
                />
              </LedgerField>
            </div>

            <div className="flex flex-wrap gap-2">
              <Button type="submit">{t('Statement_Action_View')}</Button>
              <Button
                type="button"
                variant="secondary"
                onClick={() => applyFilters({ range: 'year' })}
              >
                {t('Statement_Range_ThisYear')}
              </Button>
              <Button
                type="button"
                variant="secondary"
                onClick={() => applyFilters({ range: 'previous' })}
              >
                {t('Statement_Range_PreviousYear')}
              </Button>
              <Button
                type="button"
                variant="secondary"
                onClick={() => applyFilters({ range: 'last12' })}
              >
                {t('Statement_Range_Last12Months')}
              </Button>
              <Button type="button" variant="outline" onClick={printReport}>
                {t('Statement_Action_Print')}
              </Button>
            </div>
          </form>
        </CardContent>
      </Card>

      {statement.isPending ? <LedgerSkeleton rows={6} /> : null}

      {statement.isError ? (
        <LedgerError
          message={errorMessage(statement.error)}
          onRetry={() => void statement.refetch()}
        />
      ) : null}

      {data ? (
        <>
          {data.warnings.length > 0 ? (
            <Card role="note" className="print:break-inside-avoid">
              <CardContent className="px-4 py-4">
                <p className="font-medium">{t('Statement_Warning_Title')}</p>
                <ul className="mt-2 list-disc pl-5 text-sm">
                  {data.warnings.map((warning) => (
                    <li key={`${warning.kind}-${warning.accountName}`}>
                      {warning.kind === 'BankChainNotReconstructed'
                        ? t('Statement_Warning_BankChain', { p0: warning.accountName })
                        : t('Statement_Warning_BankBalance', { p0: warning.accountName })}
                    </li>
                  ))}
                </ul>
              </CardContent>
            </Card>
          ) : null}

          <section className="grid gap-4 lg:grid-cols-2 print:block">
            <BalanceTable
              title={t('Statement_Balances_Bank')}
              rows={data.bankBalances}
              opening={data.openingBank}
              closing={data.closingBank}
            />
            <BalanceTable
              title={t('Statement_Balances_Cash')}
              rows={data.cashBalances}
              opening={data.openingCash}
              closing={data.closingCash}
            />
          </section>

          <Card className="print:break-inside-avoid print:border-0 print:shadow-none">
            <CardContent className="flex flex-wrap items-end gap-6 px-4 py-4">
              <div>
                <p className="text-sm text-muted-foreground">
                  {t('Statement_Balances_Total')} · {t('Statement_Balances_Opening')}
                </p>
                <Amount value={data.openingTotal} className="text-lg font-semibold" />
              </div>
              <div>
                <p className="text-sm text-muted-foreground">
                  {t('Statement_Balances_Total')} · {t('Statement_Balances_Closing')}
                </p>
                <Amount value={data.closingTotal} className="text-lg font-semibold" />
              </div>
            </CardContent>
          </Card>

          <Card className="print:break-inside-avoid print:border-0 print:shadow-none">
            <CardContent className="flex flex-col gap-2 px-4 py-4">
              <h2 className="font-medium">{t('Statement_Monthly_Title')}</h2>
              <div className="w-full overflow-x-auto">
                <table className="w-full text-sm">
                  <thead>
                    <tr className="border-b border-border text-left">
                      <th rowSpan={2} className="px-2 py-2 font-medium">
                        {t('Statement_Monthly_Month')}
                      </th>
                      <th colSpan={4} className="px-2 py-2 text-center font-medium">
                        {t('Statement_Balances_Bank')}
                      </th>
                      <th colSpan={4} className="px-2 py-2 text-center font-medium">
                        {t('Statement_Balances_Cash')}
                      </th>
                      <th rowSpan={2} className="px-2 py-2 text-right font-medium">
                        {t('Statement_Monthly_TotalBalance')}
                      </th>
                    </tr>
                    <tr className="border-b border-border">
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Statement_Monthly_Incomes')}
                      </th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Statement_Monthly_Expenses')}
                      </th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Statement_Monthly_Transfers')}
                      </th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Statement_Monthly_Balance')}
                      </th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Statement_Monthly_Incomes')}
                      </th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Statement_Monthly_Expenses')}
                      </th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Statement_Monthly_Transfers')}
                      </th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Statement_Monthly_Balance')}
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.months.map((month) => (
                      <tr key={month.month} className="border-b border-border last:border-0">
                        <th scope="row" className="px-2 py-2 text-left font-medium whitespace-nowrap">
                          {formatMonth(month.month, i18n.language)}
                        </th>
                        <td className="px-2 py-2 text-right">
                          <Amount value={month.bankIncomes} />
                        </td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={month.bankExpenses} />
                        </td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={month.bankTransfers} />
                        </td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={month.bankClosing} />
                        </td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={month.cashIncomes} />
                        </td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={month.cashExpenses} />
                        </td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={month.cashTransfers} />
                        </td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={month.cashClosing} />
                        </td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={month.closing} />
                        </td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot>
                    <tr>
                      <th scope="row" className="px-2 py-2 text-left font-medium">
                        {t('Statement_Monthly_Total')}
                      </th>
                      <td className="px-2 py-2 text-right">
                        <Amount value={totalBankIncomes} />
                      </td>
                      <td className="px-2 py-2 text-right">
                        <Amount value={totalBankExpenses} />
                      </td>
                      <td className="px-2 py-2 text-right">
                        <Amount value={totalBankTransfers} />
                      </td>
                      <td className="px-2 py-2 text-right">
                        <Amount value={data.closingBank} />
                      </td>
                      <td className="px-2 py-2 text-right">
                        <Amount value={totalCashIncomes} />
                      </td>
                      <td className="px-2 py-2 text-right">
                        <Amount value={totalCashExpenses} />
                      </td>
                      <td className="px-2 py-2 text-right">
                        <Amount value={totalCashTransfers} />
                      </td>
                      <td className="px-2 py-2 text-right">
                        <Amount value={data.closingCash} />
                      </td>
                      <td className="px-2 py-2 text-right">
                        <Amount value={data.closingTotal} />
                      </td>
                    </tr>
                  </tfoot>
                </table>
              </div>
            </CardContent>
          </Card>

          <section className="grid gap-4 lg:grid-cols-2 print:block">
            <CategoryTotals
              title={t('Statement_Categories_Income')}
              totals={data.incomeTotals}
              total={totalIncomeTotals}
            />
            <CategoryTotals
              title={t('Statement_Categories_Expense')}
              totals={data.expenseTotals}
              total={totalExpenseTotals}
            />
          </section>

          <p className="text-sm">
            <strong>{t('Statement_Categories_Transfers')}:</strong>{' '}
            <Amount value={data.transfers} />
          </p>

          <Card className="print:border-0 print:shadow-none">
            <CardContent className="flex flex-col gap-4 px-4 py-4">
              <h2 className="font-medium">{t('Statement_Details_Title')}</h2>
              {data.details.map((detail) => (
                <MonthDetails key={detail.month} detail={detail} />
              ))}
            </CardContent>
          </Card>

          <footer className="text-sm text-muted-foreground">
            {t('Statement_Footer_Generated', {
              p0: formatDate(todayISO(), i18n.language),
            })}
          </footer>
        </>
      ) : null}
    </div>
  )
}
