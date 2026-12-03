import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'

import { translateFieldError } from '@/api/errors'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog'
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
import { BankingError, BankingNav, BankingSkeleton } from '@/features/banking/BankingUi'
import { useBankAccounts, useRenameBankAccount } from '@/features/banking/api'
import { fieldErrors, useBankingErrorMessage } from '@/features/banking/errors'
import type { BankAccountSummary } from '@/features/banking/types'

function RenameAccountDialog({
  account,
  onDone,
}: {
  account: BankAccountSummary
  onDone: () => void
}) {
  const { t } = useTranslation('banking')
  const [open, setOpen] = useState(false)
  const [name, setName] = useState(account.displayName)
  const rename = useRenameBankAccount(account.id)
  const errorMessage = useBankingErrorMessage()
  const errors = fieldErrors(rename.error)
  const nameError = errors.displayName?.[0]

  function handleOpenChange(next: boolean) {
    setOpen(next)
    if (next) {
      setName(account.displayName)
      rename.reset()
    }
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    rename.mutate(name, {
      onSuccess: () => {
        setOpen(false)
        onDone()
      },
    })
  }

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogTrigger asChild>
        <Button type="button" variant="secondary" size="sm">
          {t('Action_Rename')}
        </Button>
      </DialogTrigger>
      <DialogContent>
        <form onSubmit={handleSubmit} className="flex flex-col gap-4">
          <DialogHeader>
            <DialogTitle>{t('Account_RenameTitle')}</DialogTitle>
            <DialogDescription>{account.maskedIban}</DialogDescription>
          </DialogHeader>

          <div className="flex flex-col gap-2">
            <Label htmlFor={`rename-${account.id}`}>{t('Column_DisplayName')}</Label>
            <Input
              id={`rename-${account.id}`}
              value={name}
              maxLength={100}
              onChange={(event) => setName(event.target.value)}
              aria-invalid={Boolean(nameError)}
            />
            {nameError ? (
              <p role="alert" className="text-sm text-destructive">
                {translateFieldError(t, nameError)}
              </p>
            ) : null}
          </div>

          {rename.isError && !nameError ? (
            <Alert variant="destructive">
              <AlertDescription>{errorMessage(rename.error)}</AlertDescription>
            </Alert>
          ) : null}

          <DialogFooter>
            <DialogClose asChild>
              <Button type="button" variant="outline">
                {t('Action_Cancel')}
              </Button>
            </DialogClose>
            <Button type="submit" disabled={rename.isPending}>
              {t('Action_Save')}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

export function AccountsPage() {
  const { t } = useTranslation('banking')
  const accounts = useBankAccounts()
  const errorMessage = useBankingErrorMessage()
  const [notice, setNotice] = useState<string | null>(null)
  const can = useCan()
  const canOperate = can('treasury')

  const items = accounts.data?.items ?? []

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-1">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Accounts_Title')}</h1>
      </div>

      <BankingNav />

      {notice ? (
        <Alert>
          <AlertDescription>{notice}</AlertDescription>
        </Alert>
      ) : null}

      {accounts.isPending ? <BankingSkeleton rows={4} /> : null}

      {accounts.isError ? (
        <BankingError
          message={errorMessage(accounts.error)}
          onRetry={() => void accounts.refetch()}
        />
      ) : null}

      {accounts.data && items.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t('Accounts_Empty')}</p>
      ) : null}

      {accounts.data && items.length > 0 ? (
        <>
          <div className="hidden md:block">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t('Column_DisplayName')}</TableHead>
                  <TableHead>{t('Column_Iban')}</TableHead>
                  <TableHead>{t('Column_Actions')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {items.map((account) => (
                  <TableRow key={account.id}>
                    <TableCell>{account.displayName}</TableCell>
                    <TableCell className="tabular-nums">{account.maskedIban}</TableCell>
                    <TableCell>
                      <div className="flex flex-wrap gap-2">
                        <Button asChild variant="secondary" size="sm">
                          <Link to={`/banking/accounts/${account.id}`}>{t('Action_View')}</Link>
                        </Button>
                        {canOperate ? (
                          <RenameAccountDialog
                            account={account}
                            onDone={() => setNotice(t('Account_Renamed'))}
                          />
                        ) : null}
                      </div>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>

          <ul className="flex flex-col gap-3 md:hidden">
            {items.map((account) => (
              <li key={account.id}>
                <Card className="py-4">
                  <CardContent className="flex flex-col gap-3 px-4">
                    <div className="flex flex-col gap-1">
                      <span className="font-medium break-words">{account.displayName}</span>
                      <span className="text-sm text-muted-foreground tabular-nums">
                        {account.maskedIban}
                      </span>
                    </div>
                    <div className="flex flex-wrap gap-2">
                      <Button asChild variant="secondary" size="sm">
                        <Link to={`/banking/accounts/${account.id}`}>{t('Action_View')}</Link>
                      </Button>
                      {canOperate ? (
                        <RenameAccountDialog
                          account={account}
                          onDone={() => setNotice(t('Account_Renamed'))}
                        />
                      ) : null}
                    </div>
                  </CardContent>
                </Card>
              </li>
            ))}
          </ul>
        </>
      ) : null}

      <div className="flex flex-wrap gap-2">
        <Button asChild variant="outline">
          <Link to="/banking">{t('Link_Movements')}</Link>
        </Button>
      </div>
    </div>
  )
}
