import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'

import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { translateFieldError } from '@/api/errors'
import {
  BankingFieldError,
  BankingNav,
  BankingSelect,
} from '@/features/banking/BankingUi'
import { BankingApiError, useBankAccounts, useImportStatement } from '@/features/banking/api'
import { fieldErrors, useBankingErrorMessage } from '@/features/banking/errors'
import { formatDate, formatDateTime } from '@/features/banking/format'
import type { BankStatementImport } from '@/features/banking/types'

const MAX_FILE_BYTES = 5 * 1024 * 1024
const ALLOWED_EXTENSIONS = ['.xls', '.xlsx', '.csv']

function extensionOf(name: string): string {
  const dot = name.lastIndexOf('.')
  return dot >= 0 ? name.slice(dot).toLowerCase() : ''
}

function ImportResult({ result }: { result: BankStatementImport }) {
  const { t, i18n } = useTranslation('banking')
  const language = i18n.language

  if (result.outcome === 'AlreadyImported') {
    return (
      <Alert>
        <AlertDescription>
          {result.importedAtUtc
            ? t('Result_AlreadyImported', { p0: formatDateTime(result.importedAtUtc, language) })
            : t('Result_AlreadyImported', { p0: '—' })}
        </AlertDescription>
      </Alert>
    )
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle>
          {t('Result_NewAndDuplicates', { p0: result.newRows, p1: result.duplicateRows })}
        </CardTitle>
      </CardHeader>
      <CardContent className="flex flex-col gap-2 text-sm">
        <p>{t('Result_Account', { p0: result.account?.displayName ?? '—' })}</p>
        {result.skippedBeforeDate > 0 && result.firstBookingDate ? (
          <p>
            {t('Result_SkippedBeforeDate', {
              p0: result.skippedBeforeDate,
              p1: formatDate(result.firstBookingDate, language),
            })}
          </p>
        ) : null}
        {result.skippedAfterDate > 0 && result.lastBookingDate ? (
          <p>
            {t('Result_SkippedAfterDate', {
              p0: result.skippedAfterDate,
              p1: formatDate(result.lastBookingDate, language),
            })}
          </p>
        ) : null}
        {result.firstBookingDate && result.lastBookingDate ? (
          <p>
            {t('Result_Range', {
              p0: formatDate(result.firstBookingDate, language),
              p1: formatDate(result.lastBookingDate, language),
            })}
          </p>
        ) : null}
        {result.balanceWarningRow !== null ? (
          <p className="text-muted-foreground">
            {t('Result_BalanceWarning', { p0: result.balanceWarningRow })}
          </p>
        ) : null}
        <div className="pt-2">
          <Button asChild variant="secondary">
            <Link to={`/banking?accountId=${result.account?.id ?? ''}`}>
              {t('Link_Movements')}
            </Link>
          </Button>
        </div>
      </CardContent>
    </Card>
  )
}

export function ImportPage() {
  const { t } = useTranslation('banking')
  const accounts = useBankAccounts()
  const importer = useImportStatement()
  const errorMessage = useBankingErrorMessage()

  const [file, setFile] = useState<File | null>(null)
  const [fileKey, setFileKey] = useState(0)
  const [accountId, setAccountId] = useState('')
  const [fromDate, setFromDate] = useState('')
  const [toDate, setToDate] = useState('')
  const [formErrors, setFormErrors] = useState<Record<string, string>>({})

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const nextErrors: Record<string, string> = {}

    if (!file || file.size === 0) {
      nextErrors.file = t('Error_NoFile')
    } else {
      if (file.size > MAX_FILE_BYTES) {
        nextErrors.file = t('Error_TooBig')
      }
      if (!ALLOWED_EXTENSIONS.includes(extensionOf(file.name))) {
        nextErrors.file = t('Error_BadExtension')
      }
    }

    if (fromDate && toDate && fromDate > toDate) {
      nextErrors.toDate = t('Error_InvalidDateRange')
    }

    setFormErrors(nextErrors)
    if (Object.keys(nextErrors).length > 0 || !file) {
      return
    }

    importer.mutate(
      {
        file,
        accountId: accountId ? Number(accountId) : undefined,
        fromDate,
        toDate,
      },
      {
        onSuccess: () => {
          // Como el formulario Razor, el fichero se vacía al terminar para
          // que un segundo clic no lo vuelva a importar.
          setFile(null)
          setFileKey((current) => current + 1)
        },
      },
    )
  }

  const serverFieldErrors = fieldErrors(importer.error)

  function serverFieldError(field: string): string | undefined {
    const code = serverFieldErrors[field]?.[0]
    return code ? translateFieldError(t, code) : undefined
  }

  const generalError = importer.isError && Object.keys(serverFieldErrors).length === 0
    ? importer.error instanceof BankingApiError && importer.error.row !== null
      ? t('Error_Format', {
          p0: importer.error.row,
          p1: errorMessage(importer.error),
        })
      : errorMessage(importer.error)
    : null

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-1">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Import_Title')}</h1>
      </div>

      <BankingNav />

      <form onSubmit={handleSubmit} className="flex flex-col gap-4">
        <div className="flex flex-col gap-2">
          <Label htmlFor="import-file">{t('Import_File')}</Label>
          <Input
            key={fileKey}
            id="import-file"
            type="file"
            accept=".xls,.xlsx,.csv"
            onChange={(event) => {
              setFile(event.target.files?.[0] ?? null)
              setFormErrors((current) => ({ ...current, file: '' }))
            }}
            aria-invalid={Boolean(formErrors.file || serverFieldErrors.file)}
            aria-describedby="import-file-help import-file-error"
          />
          <p id="import-file-help" className="text-sm text-muted-foreground">
            {t('Import_File_Hint')}
          </p>
          <BankingFieldError
            id="import-file-error"
            message={formErrors.file || serverFieldError('file')}
          />
        </div>

        <BankingSelect
          id="import-account"
          label={t('Import_Account')}
          value={accountId}
          onChange={(value) => {
            setAccountId(value)
            setFormErrors((current) => ({ ...current, accountId: '' }))
          }}
          help={t('Import_Account_Hint')}
          error={formErrors.accountId || serverFieldError('accountId')}
          options={[
            { value: '', label: t('Import_Account_Auto') },
            ...(accounts.data?.items ?? []).map((account) => ({
              value: String(account.id),
              label: `${account.displayName} (${account.maskedIban})`,
            })),
          ]}
        />

        <div className="grid gap-3 sm:grid-cols-2">
          <div className="flex flex-col gap-2">
            <Label htmlFor="import-from">{t('Import_FromDate')}</Label>
            <Input
              id="import-from"
              type="date"
              value={fromDate}
              onChange={(event) => setFromDate(event.target.value)}
            />
            <p className="text-sm text-muted-foreground">{t('Import_FromDate_Hint')}</p>
            <BankingFieldError
              id="import-from-error"
              message={formErrors.fromDate || serverFieldError('fromDate')}
            />
          </div>
          <div className="flex flex-col gap-2">
            <Label htmlFor="import-to">{t('Import_ToDate')}</Label>
            <Input
              id="import-to"
              type="date"
              value={toDate}
              onChange={(event) => setToDate(event.target.value)}
            />
            <p className="text-sm text-muted-foreground">{t('Import_ToDate_Hint')}</p>
            <BankingFieldError
              id="import-to-error"
              message={formErrors.toDate || serverFieldError('toDate')}
            />
          </div>
        </div>

        {generalError ? (
          <Alert variant="destructive">
            <AlertDescription>{generalError}</AlertDescription>
          </Alert>
        ) : null}

        <div>
          <Button type="submit" disabled={importer.isPending}>
            {t('Action_Import')}
          </Button>
        </div>
      </form>

      {importer.data ? <ImportResult result={importer.data} /> : null}

      <div className="flex flex-wrap gap-2">
        <Button asChild variant="outline">
          <Link to="/banking/imports">{t('Link_Imports')}</Link>
        </Button>
        <Button asChild variant="outline">
          <Link to="/banking">{t('Link_Movements')}</Link>
        </Button>
      </div>
    </div>
  )
}
