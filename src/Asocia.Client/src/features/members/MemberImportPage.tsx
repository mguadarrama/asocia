import { useState, type ChangeEvent, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'

import { translateFieldError } from '@/api/errors'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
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
import { FieldError, MembersError } from '@/features/members/MembersUi'
import {
  downloadImportSample,
  useCommitImport,
  usePreviewImport,
} from '@/features/members/api'
import { fieldErrors, useMemberErrorMessage } from '@/features/members/errors'
import type { MemberImportCommit, MemberImportPreview } from '@/features/members/types'

const IMPORT_FIELD_KEYS: Record<string, string> = {
  memberNumber: 'Field_MemberNumber',
  firstName: 'Field_FirstName',
  lastName: 'Field_LastName',
  email: 'Field_Email',
  phone: 'Field_Phone',
  nationalId: 'Field_NationalId',
  joinedOn: 'Field_JoinedOn',
  alias: 'Field_Alias',
  coHolderName: 'Field_CoHolder',
}

export function MemberImportPage() {
  const { t } = useTranslation('members')
  const errorMessage = useMemberErrorMessage()
  const preview = usePreviewImport()
  const commit = useCommitImport()

  const [file, setFile] = useState<File | null>(null)
  const [fileError, setFileError] = useState<string | undefined>()
  const [result, setResult] = useState<MemberImportCommit | null>(null)
  const [downloadError, setDownloadError] = useState<unknown>(null)
  const [downloading, setDownloading] = useState(false)

  const previewErrors = fieldErrors(preview.error)
  const fileCode = previewErrors.file?.[0]
  const previewGlobalError =
    preview.error && Object.keys(previewErrors).length === 0
      ? errorMessage(preview.error)
      : undefined

  function handleFileChange(event: ChangeEvent<HTMLInputElement>) {
    setFile(event.target.files?.[0] ?? null)
    setFileError(undefined)
    setResult(null)
    preview.reset()
    commit.reset()
  }

  function handlePreview(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setFileError(undefined)
    setResult(null)
    commit.reset()

    if (!file) {
      setFileError(t('Val_FileRequired'))
      return
    }

    preview.mutate(file)
  }

  function handleConfirm() {
    if (!preview.data) {
      return
    }

    commit.mutate(preview.data.token, {
      onSuccess: (data) => setResult(data),
    })
  }

  async function handleDownloadSample() {
    setDownloading(true)
    setDownloadError(null)
    try {
      await downloadImportSample()
    } catch (error) {
      setDownloadError(error)
    } finally {
      setDownloading(false)
    }
  }

  function violationLabel(field: string, code: string): string {
    if (!field) {
      return translateFieldError(t, code)
    }

    const labelKey = IMPORT_FIELD_KEYS[field]
    const label = labelKey ? t(labelKey) : field
    return `${label}: ${translateFieldError(t, code)}`
  }

  return (
    <div className="flex flex-col gap-6">
      <h1 className="text-2xl font-semibold tracking-tight">{t('Title_Import')}</h1>

      <section className="flex flex-col gap-2">
        <h2 className="text-lg font-semibold tracking-tight">{t('Import_FormatTitle')}</h2>
        <p className="text-sm text-muted-foreground">{t('Import_FormatBody')}</p>
        <div>
          <Button
            type="button"
            variant="secondary"
            disabled={downloading}
            onClick={handleDownloadSample}
          >
            {t('Action_DownloadSample')}
          </Button>
        </div>
        {downloadError ? <MembersError message={errorMessage(downloadError)} /> : null}
      </section>

      {result ? (
        <div className="flex flex-col gap-4">
          <Alert>
            <AlertDescription>
              {t('Import_Result', { p0: result.imported, p1: result.skipped })}
            </AlertDescription>
          </Alert>
          <div className="flex flex-wrap gap-2">
            <Button asChild variant="secondary">
              <Link to="/members">{t('Action_Back')}</Link>
            </Button>
          </div>
        </div>
      ) : (
        <>
          <form onSubmit={handlePreview} className="flex flex-col gap-4">
            <div className="flex flex-col gap-2">
              <Label htmlFor="members-import-file">{t('Field_File')}</Label>
              <Input
                id="members-import-file"
                type="file"
                accept=".csv,text/csv"
                onChange={handleFileChange}
                aria-invalid={Boolean(fileError ?? fileCode)}
                aria-describedby={fileError ?? fileCode ? 'members-import-file-error' : undefined}
              />
              <FieldError
                id="members-import-file-error"
                message={
                  fileError ??
                  (fileCode ? translateFieldError(t, fileCode) : undefined)
                }
              />
            </div>

            <div className="flex flex-wrap gap-2">
              <Button type="submit" disabled={preview.isPending}>
                {t('Action_Preview')}
              </Button>
              <Button asChild variant="secondary">
                <Link to="/members">{t('Action_Cancel')}</Link>
              </Button>
            </div>
          </form>

          {previewGlobalError ? <MembersError message={previewGlobalError} /> : null}

          {preview.data ? (
            <PreviewTable
              preview={preview.data}
              onConfirm={handleConfirm}
              committing={commit.isPending}
              commitError={commit.error}
              errorMessage={errorMessage}
              violationLabel={violationLabel}
            />
          ) : null}
        </>
      )}
    </div>
  )
}

function PreviewTable({
  preview,
  onConfirm,
  committing,
  commitError,
  errorMessage,
  violationLabel,
}: {
  preview: MemberImportPreview
  onConfirm: () => void
  committing: boolean
  commitError: unknown
  errorMessage: (error: unknown) => string
  violationLabel: (field: string, code: string) => string
}) {
  const { t } = useTranslation('members')

  return (
    <section className="flex flex-col gap-4">
      <h2 className="text-lg font-semibold tracking-tight">{t('Import_PreviewTitle')}</h2>

      {preview.ignoredColumns.length > 0 ? (
        <p className="text-sm text-muted-foreground">
          {t('Import_IgnoredColumns', { p0: preview.ignoredColumns.join(', ') })}
        </p>
      ) : null}

      <p className="text-sm">
        <span>{t('Import_ValidCount', { p0: preview.validRows.length })}</span>
        {' · '}
        <span>{t('Import_ErrorCount', { p0: preview.errorRows.length })}</span>
      </p>

      <p className="text-sm text-muted-foreground">{t('Import_ConfirmInfo')}</p>

      {preview.validRows.length > 0 ? (
        <>
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{t('Import_LineHeader')}</TableHead>
                <TableHead>{t('Column_Number')}</TableHead>
                <TableHead>{t('Column_Name')}</TableHead>
                <TableHead>{t('Column_Email')}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {preview.validRows.map((row) => (
                <TableRow key={row.lineNumber}>
                  <TableCell>{row.lineNumber}</TableCell>
                  <TableCell>{row.memberNumber}</TableCell>
                  <TableCell>
                    {row.firstName} {row.lastName}
                    {row.alias ? ` (${row.alias})` : ''}
                  </TableCell>
                  <TableCell>{row.email ?? ''}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>

          {commitError ? <MembersError message={errorMessage(commitError)} /> : null}

          <div>
            <Button type="button" onClick={onConfirm} disabled={committing}>
              {t('Action_ConfirmImport')}
            </Button>
          </div>
        </>
      ) : (
        <p>{t('Import_NoValid')}</p>
      )}

      {preview.errorRows.map((row) => (
        <div key={row.lineNumber} className="rounded-md border border-border px-3 py-2 text-sm">
          <p className="font-medium">{t('Import_Line', { p0: row.lineNumber })}</p>
          <ul className="flex flex-col gap-1">
            {row.errors.map((violation, index) => (
              <li key={`${violation.field}-${violation.code}-${index}`}>
                {violationLabel(violation.field, violation.code)}
              </li>
            ))}
          </ul>
        </div>
      ))}
    </section>
  )
}
