import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { useSearchParams } from 'react-router'

import { useCan } from '@/app/permissions'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import {
  LedgerError,
  LedgerField,
  LedgerNav,
  LedgerNotice,
  LedgerSelect,
  LedgerSkeleton,
  Amount,
} from '@/features/ledger/LedgerUi'
import {
  useChangeMovementCategory,
  useLedgerMovements,
  useRemoveMovementCategory,
} from '@/features/ledger/api'
import { useLedgerErrorMessage } from '@/features/ledger/errors'
import { formatDate } from '@/features/ledger/format'
import type { ClassifiedMovementRow } from '@/features/ledger/types'

function parsePositiveInt(value: string | null): number | undefined {
  const parsed = Number.parseInt(value ?? '', 10)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : undefined
}

function MovementCategoryForm({
  row,
  onChanged,
}: {
  row: ClassifiedMovementRow
  onChanged: (message: string) => void
}) {
  const { t } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const change = useChangeMovementCategory()
  const remove = useRemoveMovementCategory()
  const [categoryId, setCategoryId] = useState(
    String(row.transaction.categoryId ?? row.options[0]?.id ?? ''),
  )
  const [error, setError] = useState<unknown>(null)

  const pending = change.isPending || remove.isPending

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)

    if (!categoryId) {
      return
    }

    change.mutate(
      { id: row.transaction.id, categoryId: Number(categoryId) },
      { onSuccess: () => onChanged(t('Movements_Changed')), onError: setError },
    )
  }

  return (
    <div className="flex flex-col gap-2">
      {error ? (
        <Alert variant="destructive">
          <AlertDescription>
            <p role="alert">{errorMessage(error)}</p>
          </AlertDescription>
        </Alert>
      ) : null}

      {row.options.length > 0 ? (
        <form className="flex flex-col gap-2 sm:flex-row sm:items-end" onSubmit={handleSubmit}>
          <LedgerField
            id={`change-category-${row.transaction.id}`}
            label={t('Action_ChangeCategory')}
          >
            <LedgerSelect
              id={`change-category-${row.transaction.id}`}
              value={categoryId}
              onChange={(event) => setCategoryId(event.target.value)}
            >
              {row.options.map((option) => (
                <option key={option.id} value={option.id}>
                  {option.name}
                </option>
              ))}
            </LedgerSelect>
          </LedgerField>
          <Button type="submit" variant="secondary" size="sm" disabled={pending}>
            {t('Action_ChangeCategory')}
          </Button>
        </form>
      ) : null}

      <div>
        <Button
          type="button"
          variant="destructive"
          size="sm"
          disabled={pending}
          onClick={() =>
            remove.mutate(row.transaction.id, {
              onSuccess: () => onChanged(t('Movements_Removed')),
              onError: setError,
            })
          }
        >
          {t('Action_Remove')}
        </Button>
      </div>
    </div>
  )
}

export function LedgerMovementsPage() {
  const { t, i18n } = useTranslation('ledger')
  const [searchParams, setSearchParams] = useSearchParams()
  const errorMessage = useLedgerErrorMessage()
  const can = useCan()
  const canOperate = can('treasury')

  const filters = {
    year: parsePositiveInt(searchParams.get('year')),
    categoryId: parsePositiveInt(searchParams.get('categoryId')),
  }

  const movements = useLedgerMovements(filters)
  const [notice, setNotice] = useState<string | null>(null)
  const [year, setYear] = useState(filters.year ? String(filters.year) : '')
  const [categoryId, setCategoryId] = useState(
    filters.categoryId ? String(filters.categoryId) : '',
  )

  function handleFilter(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const params = new URLSearchParams()
    if (year) params.set('year', year)
    if (categoryId) params.set('categoryId', categoryId)
    setSearchParams(params)
  }

  const data = movements.data

  return (
    <div className="flex flex-col gap-6">
      <h1 className="text-2xl font-semibold tracking-tight">{t('Movements_Title')}</h1>

      <LedgerNav />

      {notice ? <LedgerNotice>{notice}</LedgerNotice> : null}

      {movements.isPending ? <LedgerSkeleton rows={5} /> : null}

      {movements.isError ? (
        <LedgerError
          message={errorMessage(movements.error)}
          onRetry={() => void movements.refetch()}
        />
      ) : null}

      {data ? (
        <>
          <Card>
            <CardContent className="px-4 py-4">
              <form className="grid gap-4 sm:grid-cols-3 sm:items-end" onSubmit={handleFilter}>
                <LedgerField id="movements-year" label={t('Movements_Year')}>
                  <LedgerSelect
                    id="movements-year"
                    value={year || String(data.year)}
                    onChange={(event) => setYear(event.target.value)}
                  >
                    {data.years.map((value) => (
                      <option key={value} value={value}>
                        {value}
                      </option>
                    ))}
                  </LedgerSelect>
                </LedgerField>

                <LedgerField id="movements-category" label={t('Movements_Category')}>
                  <LedgerSelect
                    id="movements-category"
                    value={categoryId}
                    onChange={(event) => setCategoryId(event.target.value)}
                  >
                    <option value="">{t('Movements_AllCategories')}</option>
                    {data.categories.map((category) => (
                      <option key={category.id} value={category.id}>
                        {category.name}
                      </option>
                    ))}
                  </LedgerSelect>
                </LedgerField>

                <Button type="submit">{t('Action_Filter')}</Button>
              </form>
            </CardContent>
          </Card>

          {data.rows.length === 0 ? (
            <p className="text-sm text-muted-foreground">{t('Movements_Empty')}</p>
          ) : (
            <>
              <div className="hidden md:block">
                <div className="w-full overflow-x-auto rounded-lg border border-border">
                  <table className="w-full text-sm">
                    <thead>
                      <tr className="border-b border-border text-left">
                        <th className="px-2 py-2 font-medium">{t('Movements_Column_Date')}</th>
                        <th className="px-2 py-2 font-medium">{t('Movements_Column_Text')}</th>
                        <th className="px-2 py-2 text-right font-medium">
                          {t('Movements_Column_Amount')}
                        </th>
                        <th className="px-2 py-2 font-medium">{t('Movements_Column_Category')}</th>
                        {canOperate ? (
                          <th className="px-2 py-2 font-medium">{t('Movements_Column_Actions')}</th>
                        ) : null}
                      </tr>
                    </thead>
                    <tbody>
                      {data.rows.map((row) => (
                        <tr key={row.transaction.id} className="border-b border-border last:border-0">
                          <td className="px-2 py-2 whitespace-nowrap">
                            {formatDate(row.transaction.bookingDate, i18n.language)}
                          </td>
                          <td className="px-2 py-2">
                            <div className="flex flex-col">
                              <span>{row.transaction.movement}</span>
                              {row.transaction.details ? (
                                <span className="text-xs text-muted-foreground">
                                  {row.transaction.details}
                                </span>
                              ) : null}
                            </div>
                          </td>
                          <td className="px-2 py-2 text-right">
                            <Amount value={row.transaction.amount} />
                          </td>
                          <td className="px-2 py-2">{row.category?.name ?? '—'}</td>
                          {canOperate ? (
                            <td className="px-2 py-2">
                              <MovementCategoryForm row={row} onChanged={setNotice} />
                            </td>
                          ) : null}
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>

              <ul className="flex flex-col gap-3 md:hidden">
                {data.rows.map((row) => (
                  <li key={row.transaction.id}>
                    <Card>
                      <CardContent className="flex flex-col gap-3 px-4 py-4">
                        <div className="flex items-start justify-between gap-3">
                          <div className="flex min-w-0 flex-col gap-1">
                            <span className="text-xs text-muted-foreground">
                              {formatDate(row.transaction.bookingDate, i18n.language)}
                            </span>
                            <span className="font-medium break-words">
                              {row.transaction.movement}
                            </span>
                            {row.transaction.details ? (
                              <span className="text-sm text-muted-foreground break-words">
                                {row.transaction.details}
                              </span>
                            ) : null}
                            <span className="text-sm">{row.category?.name ?? '—'}</span>
                          </div>
                          <Amount value={row.transaction.amount} className="font-semibold" />
                        </div>
                        {canOperate ? (
                          <MovementCategoryForm row={row} onChanged={setNotice} />
                        ) : null}
                      </CardContent>
                    </Card>
                  </li>
                ))}
              </ul>
            </>
          )}

          <Card>
            <CardContent className="px-4 py-4">
              <h2 className="mb-3 font-medium">{t('Movements_Totals_Title')}</h2>
              <div className="w-full overflow-x-auto">
                <table className="w-full text-sm">
                  <thead>
                    <tr className="border-b border-border text-left">
                      <th className="px-2 py-2 font-medium">{t('Movements_Totals_Category')}</th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Movements_Totals_Expenses')}
                      </th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Movements_Totals_Incomes')}
                      </th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('Movements_Totals_Balance')}
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.totals.map((total) => (
                      <tr key={total.categoryName} className="border-b border-border last:border-0">
                        <td className="px-2 py-2">{total.categoryName}</td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={total.expenses} />
                        </td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={total.incomes} />
                        </td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={total.balance} />
                        </td>
                      </tr>
                    ))}
                    <tr>
                      <th scope="row" className="px-2 py-2 text-left font-medium">
                        {t('Movements_Totals_Total')}
                      </th>
                      <td className="px-2 py-2 text-right">
                        <Amount value={data.totalExpenses} />
                      </td>
                      <td className="px-2 py-2 text-right">
                        <Amount value={data.totalIncomes} />
                      </td>
                      <td className="px-2 py-2 text-right">
                        <Amount value={data.totalBalance} />
                      </td>
                    </tr>
                  </tbody>
                </table>
              </div>
            </CardContent>
          </Card>
        </>
      ) : null}
    </div>
  )
}
