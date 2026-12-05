import { useRef, useState, type DragEvent, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { PaperclipIcon, UploadIcon } from 'lucide-react'

import { useCan } from '@/app/permissions'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import {
  ConfirmDialog,
  LedgerError,
  LedgerField,
  LedgerNav,
  LedgerSkeleton,
} from '@/features/ledger/LedgerUi'
import {
  DocumentOrigin,
  documentDownloadUrl,
  documentSize,
} from '@/features/ledger/SupportingDocumentsPanel'
import {
  useDeleteDocument,
  useDocumentProposals,
  useLinkToBankTransaction,
  useLinkToCashEntry,
  usePendingDocuments,
  useUploadDocument,
} from '@/features/ledger/documentsApi'
import { useLedgerErrorMessage } from '@/features/ledger/errors'
import { formatDate, formatMoney } from '@/features/ledger/format'
import type { SupportingDocument, SupportingDocumentProposal } from '@/features/ledger/types'

function kindLabelKey(proposal: SupportingDocumentProposal): string {
  return proposal.kind === 'BankTransaction'
    ? 'Documents_Target_Bank'
    : 'Documents_Target_Cash'
}

function UploadDocumentForm() {
  const { t } = useTranslation('ledger')
  const upload = useUploadDocument()
  const errorMessage = useLedgerErrorMessage()
  const input = useRef<HTMLInputElement>(null)
  const [file, setFile] = useState<File | null>(null)
  const [amount, setAmount] = useState('')
  const [date, setDate] = useState('')
  const [notes, setNotes] = useState('')
  const [dragging, setDragging] = useState(false)

  function pick(next: File | undefined) {
    if (next) {
      setFile(next)
    }
  }

  function onDrop(event: DragEvent<HTMLDivElement>) {
    event.preventDefault()
    setDragging(false)
    pick(event.dataTransfer.files?.[0])
  }

  function onSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!file) {
      return
    }

    upload.mutate(
      { file, amount: amount || undefined, date: date || undefined, notes },
      {
        onSuccess: () => {
          setFile(null)
          setAmount('')
          setDate('')
          setNotes('')
          if (input.current) {
            input.current.value = ''
          }
        },
      },
    )
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle>{t('Documents_Upload_Title')}</CardTitle>
      </CardHeader>
      <CardContent>
        <form onSubmit={onSubmit} className="flex flex-col gap-4">
          <div
            className={`flex flex-col items-center gap-2 rounded-lg border border-dashed border-border p-4 text-center ${
              dragging ? 'bg-accent' : ''
            }`}
            onDragOver={(event) => {
              event.preventDefault()
              setDragging(true)
            }}
            onDragLeave={() => setDragging(false)}
            onDrop={onDrop}
          >
            <UploadIcon aria-hidden="true" className="text-muted-foreground" />
            <p className="text-sm text-muted-foreground">{t('Documents_Upload_Drop')}</p>
            <input
              ref={input}
              id="documents-file"
              type="file"
              className="sr-only"
              accept="image/*,application/pdf"
              onChange={(event) => pick(event.target.files?.[0])}
            />
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => input.current?.click()}
            >
              {t('Documents_Upload_Choose')}
            </Button>
            {file ? (
              <p className="text-sm font-medium break-words">{file.name}</p>
            ) : null}
          </div>

          <div className="grid gap-3 sm:grid-cols-2">
            <LedgerField id="documents-amount" label={t('Documents_Upload_Amount')}>
              <Input
                id="documents-amount"
                inputMode="decimal"
                value={amount}
                placeholder="0,00"
                onChange={(event) => setAmount(event.target.value)}
              />
            </LedgerField>
            <LedgerField id="documents-date" label={t('Documents_Upload_Date')}>
              <Input
                id="documents-date"
                type="date"
                value={date}
                onChange={(event) => setDate(event.target.value)}
              />
            </LedgerField>
          </div>

          <LedgerField id="documents-notes" label={t('Documents_Upload_Notes')}>
            <textarea
              id="documents-notes"
              className="flex min-h-16 w-full rounded-md border border-input bg-background px-3 py-2 text-base shadow-xs outline-none focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 md:text-sm"
              value={notes}
              maxLength={1000}
              onChange={(event) => setNotes(event.target.value)}
            />
          </LedgerField>

          {upload.isError ? (
            <Alert variant="destructive">
              <AlertDescription>
                <p role="alert">{errorMessage(upload.error)}</p>
              </AlertDescription>
            </Alert>
          ) : null}

          <Button type="submit" className="self-start" disabled={!file || upload.isPending}>
            {upload.isPending ? t('Documents_Uploading') : t('Documents_Upload_Submit')}
          </Button>
        </form>
      </CardContent>
    </Card>
  )
}

function ProposalLine({
  proposal,
  language,
}: {
  proposal: SupportingDocumentProposal
  language: string
}) {
  const { t } = useTranslation('ledger')

  return (
    <span>
      {t(kindLabelKey(proposal))}
      {' · '}
      {formatDate(proposal.date, language)}
      {' · '}
      {proposal.concept}
      {' · '}
      <span className="tabular-nums">{formatMoney(proposal.amount, language)}</span>
      {proposal.accountName ? ` · ${proposal.accountName}` : ''}
      {proposal.hasSupportingDocuments ? (
        <span className="text-muted-foreground"> · {t('Documents_Proposal_HasDocuments')}</span>
      ) : null}
    </span>
  )
}

function PendingDocumentCard({ document }: { document: SupportingDocument }) {
  const { t, i18n } = useTranslation('ledger')
  const can = useCan()
  const canOperate = can('treasury')
  const proposals = useDocumentProposals(document.id)
  const linkBank = useLinkToBankTransaction()
  const linkCash = useLinkToCashEntry()
  const remove = useDeleteDocument()
  const errorMessage = useLedgerErrorMessage()
  const [selectedId, setSelectedId] = useState<string>('')
  const [toDelete, setToDelete] = useState(false)

  const items = proposals.data?.items ?? []
  const selected =
    items.find((item) => String(item.id) === selectedId) ?? items[0] ?? null
  const link = selected?.kind === 'BankTransaction' ? linkBank : linkCash
  const error =
    proposals.isError || link.isError || remove.isError
      ? errorMessage(proposals.error ?? link.error ?? remove.error)
      : null

  function confirm() {
    if (!selected) {
      return
    }

    link.mutate({ id: document.id, targetId: selected.id })
  }

  return (
    <li className="flex flex-col gap-3 rounded-lg border border-border p-4">
      <div className="flex flex-col gap-1">
        <span className="font-medium break-words">{document.originalFileName}</span>
        <DocumentOrigin document={document} />
        <span className="text-xs text-muted-foreground">
          {formatDate(document.uploadedAtUtc.slice(0, 10), i18n.language)}
          {' · '}
          {documentSize(document.sizeBytes)}
          {document.amount !== null
            ? ` · ${formatMoney(document.amount, i18n.language)}`
            : ''}
        </span>
        {document.notes ? (
          <span className="text-sm text-muted-foreground break-words">{document.notes}</span>
        ) : null}
      </div>

      {proposals.isPending ? <LedgerSkeleton rows={1} /> : null}

      {proposals.data && items.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t('Documents_Proposal_None')}</p>
      ) : null}

      {items.length > 0 && selected ? (
        <div className="flex flex-col gap-2 rounded-md bg-muted/40 p-3">
          <span className="text-sm">{t('Documents_Proposal_Title')}</span>
          <span className="text-sm font-medium break-words">
            <ProposalLine proposal={selected} language={i18n.language} />
          </span>

          {canOperate ? (
            <div className="flex flex-col gap-2 sm:flex-row sm:items-end">
              {items.length > 1 ? (
                <div className="flex min-w-0 flex-1 flex-col gap-1.5">
                  <Label htmlFor={`document-proposal-${document.id}`}>
                    {t('Documents_Proposal_ChooseOther')}
                  </Label>
                  <select
                    id={`document-proposal-${document.id}`}
                    className="flex h-9 w-full min-w-0 rounded-md border border-input bg-background px-3 py-1 text-base shadow-xs outline-none focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 md:text-sm"
                    value={String(selected.id)}
                    onChange={(event) => setSelectedId(event.target.value)}
                  >
                    {items.map((item) => (
                      <option key={`${item.kind}-${item.id}`} value={String(item.id)}>
                        {`${formatDate(item.date, i18n.language)} · ${item.concept} · ${formatMoney(
                          item.amount,
                          i18n.language,
                        )}`}
                      </option>
                    ))}
                  </select>
                </div>
              ) : null}
              <Button type="button" onClick={confirm} disabled={link.isPending}>
                {t('Documents_Proposal_Confirm')}
              </Button>
            </div>
          ) : null}
        </div>
      ) : null}

      <div className="flex flex-wrap gap-2">
        <Button asChild variant="outline" size="sm">
          <a href={documentDownloadUrl(document.id)} target="_blank" rel="noreferrer">
            {t('Documents_Action_Download')}
          </a>
        </Button>
        {canOperate ? (
          <Button
            type="button"
            variant="destructive"
            size="sm"
            onClick={() => setToDelete(true)}
          >
            {t('Documents_Action_Delete')}
          </Button>
        ) : null}
      </div>

      {error ? <p role="alert" className="text-sm text-destructive">{error}</p> : null}

      <ConfirmDialog
        open={toDelete}
        onOpenChange={setToDelete}
        title={t('Documents_Delete_Title')}
        description={t('Documents_Delete_Description', { p0: document.originalFileName })}
        confirmLabel={t('Documents_Action_Delete')}
        pending={remove.isPending}
        error={remove.isError ? errorMessage(remove.error) : null}
        onConfirm={() => {
          remove.mutate(document.id, { onSuccess: () => setToDelete(false) })
        }}
      />
    </li>
  )
}

export function DocumentsPage() {
  const { t } = useTranslation('ledger')
  const can = useCan()
  const canOperate = can('treasury')
  const documents = usePendingDocuments()
  const errorMessage = useLedgerErrorMessage()

  const rows = documents.data?.items ?? []

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-1">
        <h1 className="text-2xl font-semibold tracking-tight">{t('Documents_Title')}</h1>
        <p className="text-sm text-muted-foreground">{t('Documents_Intro')}</p>
      </div>

      <LedgerNav />

      {canOperate ? <UploadDocumentForm /> : (
        <p className="text-sm text-muted-foreground">{t('Documents_ReadOnly')}</p>
      )}

      <section className="flex flex-col gap-3" aria-labelledby="documents-pending-title">
        <h2 id="documents-pending-title" className="text-lg font-semibold">
          <PaperclipIcon aria-hidden="true" className="mr-1 inline size-4 align-text-bottom" />
          {t('Documents_Pending_Title')}
        </h2>

        {documents.isPending ? <LedgerSkeleton rows={3} /> : null}

        {documents.isError ? (
          <LedgerError
            message={errorMessage(documents.error)}
            onRetry={() => void documents.refetch()}
          />
        ) : null}

        {documents.data && rows.length === 0 ? (
          <p className="text-sm text-muted-foreground">{t('Documents_Pending_Empty')}</p>
        ) : null}

        {rows.length > 0 ? (
          <ul className="flex flex-col gap-3">
            {rows.map((document) => (
              <PendingDocumentCard key={document.id} document={document} />
            ))}
          </ul>
        ) : null}
      </section>

      <SupportingDocumentsPanelHelp />
    </div>
  )
}

// Explica dónde se ven los justificantes ya vinculados, sin duplicar la
// consulta de la lista de pendientes.
function SupportingDocumentsPanelHelp() {
  const { t } = useTranslation('ledger')

  return <p className="text-sm text-muted-foreground">{t('Documents_LinkedHelp')}</p>
}

// Se exportan para los tests de la pantalla.
export { UploadDocumentForm, PendingDocumentCard }
