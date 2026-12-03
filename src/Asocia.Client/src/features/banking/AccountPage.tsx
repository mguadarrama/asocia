import { type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useParams } from 'react-router'

import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { BankingError, BankingNav, BankingSkeleton } from '@/features/banking/BankingUi'
import { useBankAccount } from '@/features/banking/api'
import { useBankingErrorMessage } from '@/features/banking/errors'
import { formatDateTime } from '@/features/banking/format'

function DetailItem({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-1">
      <dt className="text-sm font-medium text-muted-foreground">{label}</dt>
      <dd className="text-sm break-words">{children}</dd>
    </div>
  )
}

export function AccountPage() {
  const { t, i18n } = useTranslation('banking')
  const { id: idParam } = useParams()
  const id = Number(idParam)
  const account = useBankAccount(id)
  const errorMessage = useBankingErrorMessage()

  if (!Number.isInteger(id) || id <= 0) {
    return (
      <div className="flex flex-col gap-6">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Accounts_Title')}</h1>
        <p>{t('Account_NotFound')}</p>
      </div>
    )
  }

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-2">
        <h1 className="text-2xl font-semibold tracking-tight">
          {account.data
            ? t('Account_Title', { p0: account.data.displayName })
            : t('Accounts_Title')}
        </h1>
        <Link to="/banking/accounts" className="text-sm underline-offset-4 hover:underline">
          {t('Action_Back')}
        </Link>
      </div>

      <BankingNav />

      {account.isPending ? <BankingSkeleton rows={4} /> : null}

      {account.isError ? (
        <BankingError
          message={errorMessage(account.error)}
          onRetry={() => void account.refetch()}
        />
      ) : null}

      {account.data ? (
        <Card>
          <CardContent className="px-4 py-4">
            <dl className="grid gap-4 sm:grid-cols-2">
              <DetailItem label={t('Column_DisplayName')}>{account.data.displayName}</DetailItem>
              <DetailItem label={t('Account_FullIban')}>
                <span className="tabular-nums">{account.data.iban}</span>
              </DetailItem>
              <DetailItem label={t('Account_Parser')}>{account.data.parserKey}</DetailItem>
              <DetailItem label={t('Account_CreatedAt')}>
                {formatDateTime(account.data.createdAtUtc, i18n.language)}
              </DetailItem>
            </dl>
          </CardContent>
        </Card>
      ) : null}

      <div>
        <Button asChild variant="outline">
          <Link to="/banking/accounts">{t('Action_Back')}</Link>
        </Button>
      </div>
    </div>
  )
}
