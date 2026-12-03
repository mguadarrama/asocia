import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'

import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { useCan } from '@/app/permissions'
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
  LedgerError,
  LedgerField,
  LedgerNav,
  LedgerNotice,
  LedgerSkeleton,
} from '@/features/ledger/LedgerUi'
import {
  useCashAccounts,
  useCreateCashAccount,
  useToggleCashAccount,
  useUpdateCashAccount,
} from '@/features/ledger/api'
import {
  LedgerApiError,
  fieldErrors,
  useFieldError,
  useLedgerErrorMessage,
} from '@/features/ledger/errors'
import { formatDate, parseAmount } from '@/features/ledger/format'
import type { CashAccountRow } from '@/features/ledger/types'

function CashAccountForm({
  initial,
  onClose,
  onSaved,
}: {
  initial?: CashAccountRow
  onClose: () => void
  onSaved: (message: string) => void
}) {
  const { t } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const fieldError = useFieldError()
  const create = useCreateCashAccount()
  const update = useUpdateCashAccount(initial?.id ?? 0)

  const [name, setName] = useState(initial?.name ?? '')
  const [openingBalance, setOpeningBalance] = useState(
    initial ? initial.openingBalance.toFixed(2) : '',
  )
  const [openingDate, setOpeningDate] = useState(initial?.openingDate ?? '')
  const [isActive, setIsActive] = useState(initial?.isActive ?? true)
  const [error, setError] = useState<unknown>(null)

  const pending = create.isPending || update.isPending
  const errors = fieldErrors(error)

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)

    const balance = parseAmount(openingBalance)
    if (balance === null) {
      setError(new Error(t('CashAccounts_Error_OpeningBalanceInvalid')))
      return
    }

    const input = {
      name: name.trim(),
      openingBalance: balance,
      openingDate,
      isActive,
    }

    const options = {
      onSuccess: () =>
        onSaved(initial ? t('CashAccounts_Updated') : t('CashAccounts_Created')),
      onError: setError,
    }

    if (initial) {
      update.mutate(input, options)
    } else {
      create.mutate(input, options)
    }
  }

  const localError = error
    ? error instanceof LedgerApiError
      ? errorMessage(error)
      : (error as Error).message
    : null

  return (
    <form className="flex flex-col gap-4" onSubmit={handleSubmit}>
      <LedgerField id="account-name" label={t('CashAccounts_Form_Name')} error={fieldError(errors, 'name')}>
        <Input
          id="account-name"
          value={name}
          maxLength={100}
          onChange={(event) => setName(event.target.value)}
          required
        />
      </LedgerField>

      <LedgerField
        id="account-opening-balance"
        label={t('CashAccounts_Form_OpeningBalance')}
        error={fieldError(errors, 'openingBalance')}
      >
        <Input
          id="account-opening-balance"
          inputMode="decimal"
          value={openingBalance}
          onChange={(event) => setOpeningBalance(event.target.value)}
          required
        />
      </LedgerField>

      <LedgerField
        id="account-opening-date"
        label={t('CashAccounts_Form_OpeningDate')}
        error={fieldError(errors, 'openingDate')}
      >
        <Input
          id="account-opening-date"
          type="date"
          value={openingDate}
          onChange={(event) => setOpeningDate(event.target.value)}
          required
        />
      </LedgerField>

      <label className="flex items-center gap-2 text-sm">
        <input
          type="checkbox"
          className="size-4 accent-primary"
          checked={isActive}
          onChange={(event) => setIsActive(event.target.checked)}
        />
        {t('CashAccounts_Form_IsActive')}
      </label>

      {localError ? (
        <Alert variant="destructive">
          <AlertDescription>
            <p role="alert">{localError}</p>
          </AlertDescription>
        </Alert>
      ) : null}

      <DialogFooter>
        <Button type="button" variant="outline" onClick={onClose} disabled={pending}>
          {t('common:Ui_Cancel')}
        </Button>
        <Button type="submit" disabled={pending}>
          {t('Action_Save')}
        </Button>
      </DialogFooter>
    </form>
  )
}

export function CashAccountsPage() {
  const { t, i18n } = useTranslation('ledger')
  const errorMessage = useLedgerErrorMessage()
  const accounts = useCashAccounts()
  const toggle = useToggleCashAccount()
  const can = useCan()
  const canOperate = can('treasury')

  const [notice, setNotice] = useState<string | null>(null)
  const [formOpen, setFormOpen] = useState(false)
  const [editing, setEditing] = useState<CashAccountRow | null>(null)

  function openCreate() {
    setEditing(null)
    setFormOpen(true)
  }

  function openEdit(row: CashAccountRow) {
    setEditing(row)
    setFormOpen(true)
  }

  function closeForm() {
    setFormOpen(false)
    setEditing(null)
  }

  const rows = accounts.data?.items ?? []

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <h1 className="text-2xl font-semibold tracking-tight">{t('CashAccounts_Title')}</h1>
        {canOperate ? (
          <Button type="button" onClick={openCreate}>
            {t('CashAccounts_Create_Title')}
          </Button>
        ) : null}
      </div>

      <LedgerNav />

      {notice ? <LedgerNotice>{notice}</LedgerNotice> : null}

      {toggle.isError ? <LedgerError message={errorMessage(toggle.error)} /> : null}

      {accounts.isPending ? <LedgerSkeleton rows={4} /> : null}

      {accounts.isError ? (
        <LedgerError
          message={errorMessage(accounts.error)}
          onRetry={() => void accounts.refetch()}
        />
      ) : null}

      {accounts.data ? (
        rows.length === 0 ? (
          <p className="text-sm text-muted-foreground">{t('CashAccounts_Empty')}</p>
        ) : (
          <>
            <div className="hidden md:block">
              <div className="w-full overflow-x-auto rounded-lg border border-border">
                <table className="w-full text-sm">
                  <thead>
                    <tr className="border-b border-border text-left">
                      <th className="px-2 py-2 font-medium">{t('CashAccounts_Column_Name')}</th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('CashAccounts_Column_OpeningBalance')}
                      </th>
                      <th className="px-2 py-2 font-medium">
                        {t('CashAccounts_Column_OpeningDate')}
                      </th>
                      <th className="px-2 py-2 text-right font-medium">
                        {t('CashAccounts_Column_Balance')}
                      </th>
                      <th className="px-2 py-2 font-medium">{t('CashAccounts_Column_Status')}</th>
                      {canOperate ? (
                        <th className="px-2 py-2 font-medium">{t('CashAccounts_Column_Actions')}</th>
                      ) : null}
                    </tr>
                  </thead>
                  <tbody>
                    {rows.map((row) => (
                      <tr key={row.id} className="border-b border-border last:border-0">
                        <td className="px-2 py-2">{row.name}</td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={row.openingBalance} />
                        </td>
                        <td className="px-2 py-2 whitespace-nowrap">
                          {formatDate(row.openingDate, i18n.language)}
                        </td>
                        <td className="px-2 py-2 text-right">
                          <Amount value={row.balance} />
                        </td>
                        <td className="px-2 py-2">
                          <Badge variant={row.isActive ? 'secondary' : 'outline'}>
                            {row.isActive ? t('Status_Active') : t('Status_Inactive')}
                          </Badge>
                        </td>
                        <td className="px-2 py-2">
                          <div className="flex flex-wrap gap-2">
                            {canOperate ? (
                              <>
                                <Button type="button" variant="outline" size="sm" onClick={() => openEdit(row)}>
                                  {t('Action_Edit')}
                                </Button>
                                <Button
                                  type="button"
                                  variant="secondary"
                                  size="sm"
                                  disabled={toggle.isPending}
                                  onClick={() =>
                                    toggle.mutate(row.id, {
                                      onSuccess: () => setNotice(t('CashAccounts_Toggled')),
                                    })
                                  }
                                >
                                  {row.isActive ? t('Action_Deactivate') : t('Action_Activate')}
                                </Button>
                              </>
                            ) : null}
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>

            <ul className="flex flex-col gap-3 md:hidden">
              {rows.map((row) => (
                <li key={row.id}>
                  <Card>
                    <CardContent className="flex flex-col gap-2 px-4 py-4">
                      <div className="flex items-start justify-between gap-3">
                        <span className="font-medium break-words">{row.name}</span>
                        <Badge variant={row.isActive ? 'secondary' : 'outline'}>
                          {row.isActive ? t('Status_Active') : t('Status_Inactive')}
                        </Badge>
                      </div>
                      <dl className="grid grid-cols-2 gap-2 text-sm">
                        <div>
                          <dt className="text-muted-foreground">
                            {t('CashAccounts_Column_OpeningBalance')}
                          </dt>
                          <dd>
                            <Amount value={row.openingBalance} />
                          </dd>
                        </div>
                        <div>
                          <dt className="text-muted-foreground">
                            {t('CashAccounts_Column_Balance')}
                          </dt>
                          <dd>
                            <Amount value={row.balance} />
                          </dd>
                        </div>
                        <div>
                          <dt className="text-muted-foreground">
                            {t('CashAccounts_Column_OpeningDate')}
                          </dt>
                          <dd>{formatDate(row.openingDate, i18n.language)}</dd>
                        </div>
                      </dl>
                      <div className="flex flex-wrap gap-2">
                        {canOperate ? (
                          <>
                            <Button type="button" variant="outline" size="sm" onClick={() => openEdit(row)}>
                              {t('Action_Edit')}
                            </Button>
                            <Button
                              type="button"
                              variant="secondary"
                              size="sm"
                              disabled={toggle.isPending}
                              onClick={() =>
                                toggle.mutate(row.id, {
                                  onSuccess: () => setNotice(t('CashAccounts_Toggled')),
                                })
                              }
                            >
                              {row.isActive ? t('Action_Deactivate') : t('Action_Activate')}
                            </Button>
                          </>
                        ) : null}
                      </div>
                    </CardContent>
                  </Card>
                </li>
              ))}
            </ul>
          </>
        )
      ) : null}

      <Dialog open={formOpen} onOpenChange={(open) => !open && closeForm()}>
        <DialogContent className="max-h-[90vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {editing ? t('CashAccounts_Edit_Title') : t('CashAccounts_Create_Title')}
            </DialogTitle>
          </DialogHeader>
          <CashAccountForm
            initial={editing ?? undefined}
            onClose={closeForm}
            onSaved={(message) => {
              closeForm()
              setNotice(message)
            }}
          />
        </DialogContent>
      </Dialog>
    </div>
  )
}
