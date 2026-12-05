import { useEffect, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useSearchParams } from 'react-router'

import { useCan } from '@/app/permissions'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import {
  Amount,
  ConfirmDialog,
  LedgerError,
  LedgerField,
  LedgerNav,
  LedgerNotice,
  LedgerSelect,
  LedgerSkeleton,
} from '@/features/ledger/LedgerUi'
import { SupportingDocumentsButton } from '@/features/ledger/SupportingDocumentsPanel'
import {
  useCashBook,
  useCashEntry,
  useCreateCashEntry,
  useDeleteCashEntry,
  useFeeMembers,
  useRecordFeePayment,
  useUpdateCashEntry,
  type CashFilters,
} from '@/features/ledger/api'
import {
  LedgerApiError,
  fieldErrors,
  useFieldError,
  useLedgerErrorMessage,
} from '@/features/ledger/errors'
import {
  amountInputValue,
  formatDate,
  formatMoney,
  formatPeriod,
  monthKey,
  parseAmount,
} from '@/features/ledger/format'
import type {
  CashBookPage,
  CashEntryRow,
  CashFeeMember,
  CashFeeMonth,
  LedgerCategory,
  LedgerCategoryKind,
} from '@/features/ledger/types'

type EntrySide = 'in' | 'out'

function sideOf(kind: LedgerCategoryKind): EntrySide | 'both' {
  return kind === 'Income' ? 'in' : kind === 'Expense' ? 'out' : 'both'
}

/** Mensaje de un error local (texto ya traducido) o de la API. */
function errorText(error: unknown, translate: (value: unknown) => string): string | null {
  if (!error) {
    return null
  }

  return error instanceof LedgerApiError ? translate(error) : (error as Error).message
}

function categoryAllowed(category: LedgerCategory, side: EntrySide): boolean {
  const categorySide = sideOf(category.kind)
  return (categorySide === 'both' || categorySide === side) && category.isActive
}

function parsePositiveInt(value: string | null): number | undefined {
  const parsed = Number.parseInt(value ?? '', 10)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : undefined
}

function defaultFeeMonth(member: CashFeeMember): CashFeeMonth | undefined {
  return (
    member.months.find((month) => month.suggested) ??
    member.months.find((month) => !month.paid) ??
    member.months[0]
  )
}

function NewEntryForm({
  page,
  onCreated,
}: {
  page: CashBookPage
  onCreated: (message: string) => void
}) {
  const { t } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const fieldError = useFieldError()
  const create = useCreateCashEntry()

  const [date, setDate] = useState(page.today)
  const [description, setDescription] = useState('')
  const [side, setSide] = useState<EntrySide>('in')
  const [amount, setAmount] = useState('')
  const [categoryId, setCategoryId] = useState('')
  const [error, setError] = useState<unknown>(null)

  const accountId = page.accountId ?? page.accounts[0]?.id
  const errors = fieldErrors(error)

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)

    const value = parseAmount(amount)
    if (value === null || value <= 0) {
      setError(new Error(t('Cash_Error_AmountInvalid')))
      return
    }

    if (!accountId) {
      setError(new Error(t('Cash_NoAccounts')))
      return
    }

    create.mutate(
      {
        cashAccountId: accountId,
        date,
        description: description.trim(),
        amount: side === 'out' ? -value : value,
        categoryId: categoryId ? Number(categoryId) : null,
      },
      {
        onSuccess: () => {
          setDescription('')
          setAmount('')
          onCreated(t('Cash_EntryCreated'))
        },
        onError: setError,
      },
    )
  }

  const categories = page.categories.filter((category) => categoryAllowed(category, side))
  const localError = errorText(error, errorMessage)

  return (
    <Card>
      <CardHeader>
        <CardTitle>{t('Cash_NewEntry')}</CardTitle>
      </CardHeader>
      <CardContent>
        <form className="flex flex-col gap-4" onSubmit={handleSubmit}>
          <div className="grid gap-4 sm:grid-cols-2">
            <LedgerField id="new-entry-date" label={t('Cash_Form_Date')} error={fieldError(errors, 'date')}>
              <Input
                id="new-entry-date"
                type="date"
                value={date}
                onChange={(event) => setDate(event.target.value)}
                required
              />
            </LedgerField>

            <LedgerField
              id="new-entry-description"
              label={t('Cash_Form_Description')}
              error={fieldError(errors, 'description')}
            >
              <Input
                id="new-entry-description"
                value={description}
                maxLength={300}
                onChange={(event) => setDescription(event.target.value)}
                required
              />
            </LedgerField>

            <LedgerField id="new-entry-type" label={t('Cash_Form_Type')}>
              <LedgerSelect
                id="new-entry-type"
                value={side}
                onChange={(event) => {
                  setSide(event.target.value as EntrySide)
                  setCategoryId('')
                }}
              >
                <option value="in">{t('Cash_Type_In')}</option>
                <option value="out">{t('Cash_Type_Out')}</option>
              </LedgerSelect>
            </LedgerField>

            <LedgerField
              id="new-entry-amount"
              label={t('Cash_Form_Amount')}
              error={fieldError(errors, 'amount')}
            >
              <Input
                id="new-entry-amount"
                inputMode="decimal"
                value={amount}
                onChange={(event) => setAmount(event.target.value)}
                required
              />
            </LedgerField>

            <LedgerField id="new-entry-category" label={t('Cash_Form_Category')}>
              <LedgerSelect
                id="new-entry-category"
                value={categoryId}
                onChange={(event) => setCategoryId(event.target.value)}
              >
                <option value="">{t('Cash_Form_NoCategory')}</option>
                {categories.map((category) => (
                  <option key={category.id} value={category.id}>
                    {category.name}
                  </option>
                ))}
              </LedgerSelect>
            </LedgerField>
          </div>

          {localError ? (
            <Alert variant="destructive">
              <AlertDescription>
                <p role="alert">{localError}</p>
              </AlertDescription>
            </Alert>
          ) : null}

          <div>
            <Button type="submit" size="lg" className="w-full sm:w-auto" disabled={create.isPending}>
              {t('Cash_Action_Add')}
            </Button>
          </div>
        </form>
      </CardContent>
    </Card>
  )
}

function EditEntryForm({
  entryId,
  onClose,
  onSaved,
}: {
  entryId: number
  onClose: () => void
  onSaved: (message: string) => void
}) {
  const { t } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const fieldError = useFieldError()
  const update = useUpdateCashEntry(entryId)
  const entry = useCashEntry(entryId)

  const [date, setDate] = useState('')
  const [description, setDescription] = useState('')
  const [side, setSide] = useState<EntrySide>('in')
  const [amount, setAmount] = useState('')
  const [categoryId, setCategoryId] = useState('')
  const [error, setError] = useState<unknown>(null)

  useEffect(() => {
    if (!entry.data) {
      return
    }

    setDate(entry.data.entry.date)
    setDescription(entry.data.entry.description)
    setSide(entry.data.entry.amount < 0 ? 'out' : 'in')
    setAmount(amountInputValue(entry.data.entry.amount))
    setCategoryId(entry.data.entry.categoryId ? String(entry.data.entry.categoryId) : '')
  }, [entry.data])

  const errors = fieldErrors(error)

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)

    const value = parseAmount(amount)
    if (value === null || value <= 0) {
      setError(new Error(t('Cash_Error_AmountInvalid')))
      return
    }

    const locked = entry.data?.entry.isFeePayment === true
    const finalDate = locked ? entry.data!.entry.date : date
    const finalAmount = locked
      ? entry.data!.entry.amount
      : side === 'out'
        ? -value
        : value

    update.mutate(
      {
        date: finalDate,
        description: description.trim(),
        amount: finalAmount,
        categoryId: categoryId ? Number(categoryId) : null,
      },
      {
        onSuccess: () => onSaved(t('Cash_EntryUpdated')),
        onError: setError,
      },
    )
  }

  if (entry.isPending) {
    return <LedgerSkeleton rows={3} />
  }

  if (entry.isError || !entry.data) {
    return (
      <LedgerError
        message={entry.isError ? errorMessage(entry.error) : t('Cash_Error_Unexpected')}
        onRetry={() => void entry.refetch()}
      />
    )
  }

  const locked = entry.data.entry.isFeePayment
  const categories = entry.data.categories.filter(
    (category) => category.isActive || String(category.id) === categoryId,
  )
  const localError = errorText(error, errorMessage)

  return (
    <form className="flex flex-col gap-4" onSubmit={handleSubmit}>
      {locked ? (
        <p role="note" className="rounded-md border border-border bg-muted px-3 py-2 text-sm">
          {t('Cash_Edit_FeeLocked')}
        </p>
      ) : null}

      <div className="grid gap-4 sm:grid-cols-2">
        <LedgerField id="edit-entry-date" label={t('Cash_Form_Date')} error={fieldError(errors, 'date')}>
          <Input
            id="edit-entry-date"
            type="date"
            value={date}
            disabled={locked}
            onChange={(event) => setDate(event.target.value)}
            required
          />
        </LedgerField>

        <LedgerField
          id="edit-entry-description"
          label={t('Cash_Form_Description')}
          error={fieldError(errors, 'description')}
        >
          <Input
            id="edit-entry-description"
            value={description}
            maxLength={300}
            onChange={(event) => setDescription(event.target.value)}
            required
          />
        </LedgerField>

        <LedgerField id="edit-entry-type" label={t('Cash_Form_Type')}>
          <LedgerSelect
            id="edit-entry-type"
            value={side}
            disabled={locked}
            onChange={(event) => setSide(event.target.value as EntrySide)}
          >
            <option value="in">{t('Cash_Type_In')}</option>
            <option value="out">{t('Cash_Type_Out')}</option>
          </LedgerSelect>
        </LedgerField>

        <LedgerField
          id="edit-entry-amount"
          label={t('Cash_Form_Amount')}
          error={fieldError(errors, 'amount')}
        >
          <Input
            id="edit-entry-amount"
            inputMode="decimal"
            value={amount}
            disabled={locked}
            onChange={(event) => setAmount(event.target.value)}
            required
          />
        </LedgerField>

        <LedgerField id="edit-entry-category" label={t('Cash_Form_Category')}>
          <LedgerSelect
            id="edit-entry-category"
            value={categoryId}
            onChange={(event) => setCategoryId(event.target.value)}
          >
            <option value="">{t('Cash_Form_NoCategory')}</option>
            {categories.map((category) => (
              <option key={category.id} value={category.id}>
                {category.name}
              </option>
            ))}
          </LedgerSelect>
        </LedgerField>
      </div>

      {localError ? (
        <Alert variant="destructive">
          <AlertDescription>
            <p role="alert">{localError}</p>
          </AlertDescription>
        </Alert>
      ) : null}

      <DialogFooter>
        <Button type="button" variant="outline" onClick={onClose} disabled={update.isPending}>
          {t('common:Ui_Cancel')}
        </Button>
        <Button type="submit" disabled={update.isPending}>
          {t('Action_Save')}
        </Button>
      </DialogFooter>
    </form>
  )
}

function FeeMemberOption({
  member,
  accountId,
  today,
  disabled,
  onRecorded,
}: {
  member: CashFeeMember
  accountId: number
  today: string
  disabled: boolean
  onRecorded: (message: string) => void
}) {
  const { t, i18n } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const record = useRecordFeePayment()
  const suggested = defaultFeeMonth(member)

  const [month, setMonth] = useState(suggested?.periodStart ?? '')
  const [amount, setAmount] = useState(
    suggested ? (suggested.pending > 0 ? suggested.pending : suggested.amount).toFixed(2) : '',
  )
  const [date, setDate] = useState(today)
  const [error, setError] = useState<unknown>(null)

  if (!member.hasMonthlyFee || member.months.length === 0) {
    return (
      <li className="rounded-md border border-border px-3 py-3">
        <p className="text-sm font-medium break-words">
          {member.name} ({member.number})
          {member.alias ? ` — ${member.alias}` : null}
        </p>
        <p role="note" className="text-sm text-muted-foreground">
          {t('Cash_Fee_NoMonthlyFee')}
        </p>
      </li>
    )
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)

    const value = parseAmount(amount)
    if (value === null || value <= 0) {
      setError(new Error(t('Cash_Error_AmountInvalid')))
      return
    }

    if (!month) {
      setError(new Error(t('Cash_Fee_Error_MonthRequired')))
      return
    }

    record.mutate(
      {
        memberId: member.memberId,
        month,
        amount: value,
        date,
        cashAccountId: accountId,
      },
      {
        onSuccess: () => onRecorded(t('Cash_Fee_Recorded')),
        onError: setError,
      },
    )
  }

  return (
    <li className="rounded-md border border-border px-3 py-3">
      <form className="flex flex-col gap-3" onSubmit={handleSubmit}>
        <p className="text-sm font-medium break-words">
          {member.name} ({member.number})
          {member.alias ? ` — ${member.alias}` : null}
        </p>

        <LedgerField id={`fee-month-${member.memberId}`} label={t('Cash_Fee_Month')}>
          <LedgerSelect
            id={`fee-month-${member.memberId}`}
            value={month}
            onChange={(event) => setMonth(event.target.value)}
          >
            {member.months.map((item) => (
              <option key={item.periodStart} value={item.periodStart} disabled={item.paid}>
                {formatPeriod(item.periodStart, i18n.language)} · {formatMoney(item.amount, i18n.language)}
                {item.paid ? ` ${t('Cash_Fee_MonthPaid')}` : ''}
              </option>
            ))}
          </LedgerSelect>
        </LedgerField>

        <div className="grid gap-3 sm:grid-cols-2">
          <LedgerField id={`fee-amount-${member.memberId}`} label={t('Cash_Fee_Amount')}>
            <Input
              id={`fee-amount-${member.memberId}`}
              inputMode="decimal"
              value={amount}
              onChange={(event) => setAmount(event.target.value)}
              required
            />
          </LedgerField>

          <LedgerField id={`fee-date-${member.memberId}`} label={t('Cash_Fee_Date')}>
            <Input
              id={`fee-date-${member.memberId}`}
              type="date"
              value={date}
              onChange={(event) => setDate(event.target.value)}
              required
            />
          </LedgerField>
        </div>

        {error ? (
          <Alert variant="destructive">
            <AlertDescription>
              <p role="alert">{errorText(error, errorMessage)}</p>
            </AlertDescription>
          </Alert>
        ) : null}

        <div>
          <Button type="submit" variant="secondary" disabled={disabled || record.isPending}>
            {t('Cash_Fee_Record')}
          </Button>
        </div>
      </form>
    </li>
  )
}

function FeePaymentDialog({
  open,
  onOpenChange,
  page,
  onRecorded,
}: {
  open: boolean
  onOpenChange: (open: boolean) => void
  page: CashBookPage
  onRecorded: (message: string) => void
}) {
  const { t } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const [query, setQuery] = useState('')
  const [submitted, setSubmitted] = useState<string | null>(null)
  const search = useFeeMembers(submitted ?? '', submitted !== null)
  const accountId = page.accountId ?? page.accounts[0]?.id

  function handleSearch(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSubmitted(query)
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[90vh] overflow-y-auto">
        <DialogHeader>
          <DialogTitle>{t('Cash_Action_RecordFee')}</DialogTitle>
        </DialogHeader>

        <form className="flex flex-col gap-2 sm:flex-row sm:items-end" onSubmit={handleSearch}>
          <LedgerField id="fee-search" label={t('Cash_Fee_Search')}>
            <Input
              id="fee-search"
              type="search"
              value={query}
              placeholder={t('Cash_Fee_SearchPlaceholder')}
              onChange={(event) => setQuery(event.target.value)}
            />
          </LedgerField>
          <Button type="submit" variant="secondary">
            {t('Cash_Fee_Search')}
          </Button>
        </form>

        {submitted === null ? (
          <p className="text-sm text-muted-foreground">{t('Cash_Fee_SearchHint')}</p>
        ) : null}

        {search.isPending ? <LedgerSkeleton rows={2} /> : null}

        {search.isError ? (
          <LedgerError message={errorMessage(search.error)} onRetry={() => void search.refetch()} />
        ) : null}

        {search.data ? (
          search.data.items.length === 0 ? (
            <p className="text-sm text-muted-foreground">{t('Cash_Fee_NoMembers')}</p>
          ) : accountId ? (
            <ul className="flex flex-col gap-2">
              {search.data.items.map((member) => (
                <FeeMemberOption
                  key={member.memberId}
                  member={member}
                  accountId={accountId}
                  today={page.today}
                  disabled={false}
                  onRecorded={(message) => {
                    onRecorded(message)
                    onOpenChange(false)
                  }}
                />
              ))}
            </ul>
          ) : (
            <p className="text-sm text-muted-foreground">{t('Cash_NoAccounts')}</p>
          )
        ) : null}
      </DialogContent>
    </Dialog>
  )
}

function FiltersForm({
  page,
  filters,
  onApply,
  onClear,
}: {
  page: CashBookPage
  filters: CashFilters
  onApply: (next: CashFilters) => void
  onClear: () => void
}) {
  const { t, i18n } = useTranslation('ledger')
  const [month, setMonth] = useState(filters.month ?? '')
  const [categoryId, setCategoryId] = useState(filters.categoryId ? String(filters.categoryId) : '')
  const [from, setFrom] = useState(filters.from ?? '')
  const [to, setTo] = useState(filters.to ?? '')
  const hasDates = Boolean(filters.month || filters.from || filters.to || filters.categoryId)

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    onApply({
      accountId: page.accountId ?? undefined,
      month: month || undefined,
      categoryId: categoryId ? Number(categoryId) : undefined,
      from: from || undefined,
      to: to || undefined,
    })
  }

  function changeAccount(value: string) {
    onApply({
      accountId: value ? Number(value) : undefined,
      month: month || undefined,
      categoryId: categoryId ? Number(categoryId) : undefined,
      from: from || undefined,
      to: to || undefined,
    })
  }

  return (
    <Card>
      <CardContent className="px-4 py-4">
        <form className="flex flex-col gap-4" onSubmit={handleSubmit}>
          <div className="grid gap-4 sm:grid-cols-2">
            <LedgerField id="filter-account" label={t('Cash_Filter_Account')}>
              <LedgerSelect
                id="filter-account"
                value={page.accountId ? String(page.accountId) : ''}
                onChange={(event) => changeAccount(event.target.value)}
              >
                {page.accounts.map((account) => (
                  <option key={account.id} value={account.id}>
                    {account.name}
                  </option>
                ))}
              </LedgerSelect>
            </LedgerField>

            <LedgerField id="filter-month" label={t('Cash_Filter_Month')}>
              <LedgerSelect
                id="filter-month"
                value={month}
                onChange={(event) => setMonth(event.target.value)}
              >
                <option value="">{t('Cash_Filter_AllMonths')}</option>
                {page.months.map((value) => (
                  <option key={value} value={monthKey(value)}>
                    {formatPeriod(value, i18n.language)}
                  </option>
                ))}
              </LedgerSelect>
            </LedgerField>

            <LedgerField id="filter-category" label={t('Cash_Filter_Category')}>
              <LedgerSelect
                id="filter-category"
                value={categoryId}
                onChange={(event) => setCategoryId(event.target.value)}
              >
                <option value="">{t('Cash_Filter_AllCategories')}</option>
                {page.categories.map((category) => (
                  <option key={category.id} value={category.id}>
                    {category.name}
                  </option>
                ))}
              </LedgerSelect>
            </LedgerField>
          </div>

          <details className="rounded-md border border-border px-3 py-2">
            <summary className="cursor-pointer text-sm font-medium">
              {t('Cash_Filter_More')}
            </summary>
            <div className="mt-3 grid gap-4 sm:grid-cols-2">
              <LedgerField id="filter-from" label={t('Cash_Filter_From')}>
                <Input
                  id="filter-from"
                  type="date"
                  value={from}
                  onChange={(event) => setFrom(event.target.value)}
                />
              </LedgerField>
              <LedgerField id="filter-to" label={t('Cash_Filter_To')}>
                <Input
                  id="filter-to"
                  type="date"
                  value={to}
                  onChange={(event) => setTo(event.target.value)}
                />
              </LedgerField>
            </div>
          </details>

          <div className="flex flex-wrap gap-2">
            <Button type="submit">{t('Action_Filter')}</Button>
            {hasDates ? (
              <Button type="button" variant="outline" onClick={onClear}>
                {t('Cash_Filter_Clear')}
              </Button>
            ) : null}
          </div>
        </form>
      </CardContent>
    </Card>
  )
}

function EntryActions({
  onEdit,
  onDelete,
}: {
  onEdit: () => void
  onDelete: () => void
}) {
  const { t } = useTranslation('ledger')

  return (
    <div className="flex flex-wrap gap-2">
      <Button type="button" variant="outline" size="sm" onClick={onEdit}>
        {t('Action_Edit')}
      </Button>
      <Button type="button" variant="destructive" size="sm" onClick={onDelete}>
        {t('Action_Delete')}
      </Button>
    </div>
  )
}

export function CashPage() {
  const { t, i18n } = useTranslation('ledger')
  const [searchParams, setSearchParams] = useSearchParams()
  const errorMessage = useLedgerErrorMessage()
  const can = useCan()
  const canOperate = can('treasury')

  const filters: CashFilters = {
    accountId: parsePositiveInt(searchParams.get('accountId')),
    month: searchParams.get('month') ?? undefined,
    categoryId: parsePositiveInt(searchParams.get('categoryId')),
    from: searchParams.get('from') ?? undefined,
    to: searchParams.get('to') ?? undefined,
  }

  const page = useCashBook(filters)
  const [notice, setNotice] = useState<string | null>(null)
  const [feeOpen, setFeeOpen] = useState(false)
  const [editId, setEditId] = useState<number | null>(null)
  const [deleteRow, setDeleteRow] = useState<CashEntryRow | null>(null)
  const [deleteError, setDeleteError] = useState<string | null>(null)
  const remove = useDeleteCashEntry()

  function applyFilters(next: CashFilters) {
    const params = new URLSearchParams()
    if (next.accountId) params.set('accountId', String(next.accountId))
    if (next.month) params.set('month', next.month)
    if (next.categoryId) params.set('categoryId', String(next.categoryId))
    if (next.from) params.set('from', next.from)
    if (next.to) params.set('to', next.to)
    setSearchParams(params)
  }

  function confirmDelete() {
    if (!deleteRow) {
      return
    }

    setDeleteError(null)
    remove.mutate(deleteRow.entry.id, {
      onSuccess: () => {
        setDeleteRow(null)
        setNotice(t('Cash_EntryDeleted'))
      },
      onError: (error) => setDeleteError(errorMessage(error)),
    })
  }

  const data = page.data
  const accountId = data?.accountId ?? data?.accounts[0]?.id

  return (
    <div className="flex flex-col gap-6">
      <h1 className="text-2xl font-semibold tracking-tight">{t('Cash_Title')}</h1>

      <LedgerNav />

      {notice ? <LedgerNotice>{notice}</LedgerNotice> : null}

      {page.isPending ? <LedgerSkeleton rows={5} /> : null}

      {page.isError ? (
        <LedgerError message={errorMessage(page.error)} onRetry={() => void page.refetch()} />
      ) : null}

      {data ? (
        data.accounts.length === 0 ? (
          <div className="flex flex-col items-start gap-3">
            <p className="text-sm text-muted-foreground">{t('Cash_NoAccounts')}</p>
            {canOperate ? (
              <Button asChild variant="outline">
                <Link to="/ledger/accounts">{t('CashAccounts_Create_Title')}</Link>
              </Button>
            ) : null}
          </div>
        ) : (
          <>
            <Card>
              <CardContent className="flex flex-col gap-1 px-4 py-4">
                <span className="text-sm text-muted-foreground">{t('Cash_CurrentBalance')}</span>
                <Amount value={data.currentBalance} className="text-2xl font-semibold" />
              </CardContent>
            </Card>

            {canOperate ? (
              <>
                <NewEntryForm page={data} onCreated={setNotice} />

                <div>
                  <Button
                    type="button"
                    variant="secondary"
                    size="lg"
                    className="w-full sm:w-auto"
                    disabled={!accountId}
                    onClick={() => setFeeOpen(true)}
                  >
                    {t('Cash_Action_RecordFee')}
                  </Button>
                </div>
              </>
            ) : null}

            <FiltersForm
              key={`${filters.accountId ?? ''}-${filters.month ?? ''}-${filters.categoryId ?? ''}-${filters.from ?? ''}-${filters.to ?? ''}`}
              page={data}
              filters={filters}
              onApply={applyFilters}
              onClear={() => applyFilters({ accountId: data.accountId ?? undefined })}
            />

            {data.rows.length === 0 ? (
              <p className="text-sm text-muted-foreground">{t('Cash_Empty')}</p>
            ) : (
              <>
                <div className="hidden md:block">
                  <div className="w-full overflow-x-auto rounded-lg border border-border">
                    <table className="w-full text-sm">
                      <thead>
                        <tr className="border-b border-border text-left">
                          <th className="px-2 py-2 font-medium">{t('Cash_Column_Date')}</th>
                          <th className="px-2 py-2 font-medium">{t('Cash_Column_Description')}</th>
                          <th className="px-2 py-2 font-medium">{t('Cash_Column_CategoryOrMember')}</th>
                          <th className="px-2 py-2 text-right font-medium">{t('Cash_Column_In')}</th>
                          <th className="px-2 py-2 text-right font-medium">{t('Cash_Column_Out')}</th>
                          <th className="px-2 py-2 text-right font-medium">{t('Cash_Column_Balance')}</th>
                          <th className="px-2 py-2 font-medium">{t('Cash_Column_Documents')}</th>
                          {canOperate ? (
                            <th className="px-2 py-2 font-medium">{t('Cash_Column_Actions')}</th>
                          ) : null}
                        </tr>
                      </thead>
                      <tbody>
                        {data.rows.map((row) => (
                          <tr key={row.entry.id} className="border-b border-border last:border-0">
                            <td className="px-2 py-2 whitespace-nowrap">
                              {formatDate(row.entry.date, i18n.language)}
                            </td>
                            <td className="px-2 py-2">{row.entry.description}</td>
                            <td className="px-2 py-2">
                              {row.memberName ? (
                                <div className="flex flex-col">
                                  <span>{row.memberName}</span>
                                  <span className="text-xs text-muted-foreground">
                                    {t('Cash_Fee_Badge')}
                                  </span>
                                </div>
                              ) : (
                                (row.category?.name ?? '—')
                              )}
                            </td>
                            <td className="px-2 py-2 text-right">
                              {row.entry.amount > 0 ? <Amount value={row.entry.amount} /> : null}
                            </td>
                            <td className="px-2 py-2 text-right">
                              {row.entry.amount < 0 ? <Amount value={-row.entry.amount} /> : null}
                            </td>
                            <td className="px-2 py-2 text-right">
                              <Amount value={row.balanceAfter} />
                            </td>
                            <td className="px-2 py-2">
                              <SupportingDocumentsButton
                                target={{ kind: 'cash', id: row.entry.id }}
                                count={row.supportingDocumentCount}
                              />
                            </td>
                            {canOperate ? (
                              <td className="px-2 py-2">
                                <EntryActions
                                  onEdit={() => setEditId(row.entry.id)}
                                  onDelete={() => {
                                    setDeleteError(null)
                                    setDeleteRow(row)
                                  }}
                                />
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
                    <li key={row.entry.id} className="rounded-lg border border-border p-3">
                      <div className="flex items-start justify-between gap-3">
                        <div className="flex min-w-0 flex-col gap-1">
                          <span className="text-xs text-muted-foreground">
                            {formatDate(row.entry.date, i18n.language)}
                          </span>
                          <span className="font-medium break-words">{row.entry.description}</span>
                          <span className="text-sm text-muted-foreground break-words">
                            {row.memberName ?? row.category?.name ?? '—'}
                          </span>
                          {row.memberName ? (
                            <Badge variant="secondary" className="self-start">
                              {t('Cash_Fee_Badge')}
                            </Badge>
                          ) : null}
                        </div>
                        <div className="flex flex-col items-end gap-1 text-right">
                          <Amount value={row.entry.amount} className="font-semibold" />
                          <span className="text-xs text-muted-foreground">
                            {t('Cash_Column_Balance')}: {formatMoney(row.balanceAfter, i18n.language)}
                          </span>
                        </div>
                      </div>
                      {canOperate ? (
                        <div className="mt-3">
                          <EntryActions
                            onEdit={() => setEditId(row.entry.id)}
                            onDelete={() => {
                              setDeleteError(null)
                              setDeleteRow(row)
                            }}
                          />
                        </div>
                      ) : null}
                      <div className="mt-2">
                        <SupportingDocumentsButton
                          target={{ kind: 'cash', id: row.entry.id }}
                          count={row.supportingDocumentCount}
                        />
                      </div>
                    </li>
                  ))}
                </ul>

                <Card>
                  <CardContent className="px-4 py-4">
                    <table className="w-full text-sm">
                      <caption className="mb-2 text-left font-medium">
                        {t('Cash_Totals_Title')}
                      </caption>
                      <tbody>
                        <tr>
                          <th scope="row" className="text-left font-medium">
                            {t('Cash_Totals_Incomes')}
                          </th>
                          <td className="text-right">
                            <Amount value={data.totalIncomes} />
                          </td>
                          <th scope="row" className="text-left font-medium">
                            {t('Cash_Totals_Expenses')}
                          </th>
                          <td className="text-right">
                            <Amount value={data.totalExpenses} />
                          </td>
                          <th scope="row" className="text-left font-medium">
                            {t('Cash_Totals_Net')}
                          </th>
                          <td className="text-right">
                            <Amount value={data.totalNet} />
                          </td>
                        </tr>
                      </tbody>
                    </table>
                  </CardContent>
                </Card>
              </>
            )}

            {accountId ? (
              <FeePaymentDialog
                open={feeOpen}
                onOpenChange={setFeeOpen}
                page={data}
                onRecorded={setNotice}
              />
            ) : null}
          </>
        )
      ) : null}

      <Dialog open={editId !== null} onOpenChange={(open) => !open && setEditId(null)}>
        <DialogContent className="max-h-[90vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t('Cash_Edit_Title')}</DialogTitle>
          </DialogHeader>
          {editId !== null ? (
            <EditEntryForm
              entryId={editId}
              onClose={() => setEditId(null)}
              onSaved={(message) => {
                setEditId(null)
                setNotice(message)
              }}
            />
          ) : null}
        </DialogContent>
      </Dialog>

      <ConfirmDialog
        open={deleteRow !== null}
        onOpenChange={(open) => !open && setDeleteRow(null)}
        title={t('Action_Delete')}
        description={t('Confirm_Delete')}
        confirmLabel={t('Action_Delete')}
        pending={remove.isPending}
        error={deleteError}
        onConfirm={confirmDelete}
      />
    </div>
  )
}
