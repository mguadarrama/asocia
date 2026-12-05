import { useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { MailIcon, PaperclipIcon } from 'lucide-react'

import { useCan } from '@/app/permissions'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { ConfirmDialog, LedgerSkeleton } from '@/features/ledger/LedgerUi'
import {
  useDeleteDocument,
  useDocuments,
  useUnlinkDocument,
  useUploadDocument,
  type DocumentTarget,
} from '@/features/ledger/documentsApi'
import { useLedgerErrorMessage } from '@/features/ledger/errors'
import { formatDate } from '@/features/ledger/format'
import type { SupportingDocument } from '@/features/ledger/types'

export function documentSize(bytes: number): string {
  if (bytes >= 1024 * 1024) {
    return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
  }

  return `${Math.max(1, Math.round(bytes / 1024))} KB`
}

export function documentDownloadUrl(id: number): string {
  return `/api/v1/documents/${id}/file`
}

/**
 * Origen del justificante. Los que llegan por el buzon de la tarea 257 se
 * distinguen de los subidos a mano y muestran quien los envio (el socio, si
 * el remitente es uno; si no, su direccion).
 */
export function DocumentOrigin({ document }: { document: SupportingDocument }) {
  const { t } = useTranslation('ledger')

  if (document.source !== 'Email') {
    return null
  }

  const sender = document.uploadedBy ?? document.senderEmail

  return (
    <span className="inline-flex w-fit items-center gap-1 rounded-full bg-muted px-2 py-0.5 text-xs text-muted-foreground">
      <MailIcon aria-hidden="true" className="size-3" />
      <span>{t('Documents_Source_Email')}</span>
      {sender ? <span className="min-w-0 truncate">· {sender}</span> : null}
    </span>
  )
}

/** Botón 📎 con el número de justificantes; solo consulta al abrirlo. */
export function SupportingDocumentsButton({
  target,
  count,
}: {
  target: DocumentTarget
  count: number
}) {
  const { t } = useTranslation('ledger')
  const [open, setOpen] = useState(false)

  return (
    <>
      <Button
        type="button"
        variant="ghost"
        size="sm"
        className="gap-1 px-2"
        aria-label={t('Documents_Open', { p0: count })}
        onClick={() => setOpen(true)}
      >
        <PaperclipIcon aria-hidden="true" />
        <span className="tabular-nums">{count}</span>
      </Button>
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogContent className="sm:max-w-xl">
          <DialogHeader>
            <DialogTitle>{t('Documents_DialogTitle')}</DialogTitle>
            <DialogDescription>
              {target.kind === 'bank'
                ? t('Documents_DialogBank')
                : t('Documents_DialogCash')}
            </DialogDescription>
          </DialogHeader>
          <SupportingDocumentsPanel target={target} />
        </DialogContent>
      </Dialog>
    </>
  )
}

/** Lista, descarga, subida y borrado de los justificantes de un movimiento. */
export function SupportingDocumentsPanel({ target }: { target: DocumentTarget }) {
  const { t, i18n } = useTranslation('ledger')
  const can = useCan()
  const canOperate = can('treasury')
  const documents = useDocuments(target)
  const upload = useUploadDocument()
  const unlink = useUnlinkDocument()
  const remove = useDeleteDocument()
  const errorMessage = useLedgerErrorMessage()
  const input = useRef<HTMLInputElement>(null)
  const [fileError, setFileError] = useState<string | null>(null)
  const [toDelete, setToDelete] = useState<SupportingDocument | null>(null)

  function chooseFile(file: File | undefined) {
    setFileError(null)
    if (!file) {
      return
    }

    upload.mutate(
      { file, target },
      {
        onSuccess: () => {
          if (input.current) {
            input.current.value = ''
          }
        },
        onError: (error) => setFileError(errorMessage(error)),
      },
    )
  }

  const rows = documents.data?.items ?? []
  const error = documents.isError ? errorMessage(documents.error) : null

  return (
    <div className="flex flex-col gap-4">
      {documents.isPending ? <LedgerSkeleton rows={2} /> : null}

      {error ? (
        <Alert variant="destructive">
          <AlertDescription>
            <p role="alert">{error}</p>
          </AlertDescription>
        </Alert>
      ) : null}

      {documents.data && rows.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t('Documents_Empty')}</p>
      ) : null}

      {rows.length > 0 ? (
        <ul className="flex flex-col gap-2">
          {rows.map((document) => (
            <li
              key={document.id}
              className="flex flex-col gap-2 rounded-md border border-border p-3 sm:flex-row sm:items-center sm:justify-between"
            >
              <div className="flex min-w-0 flex-col gap-1">
                <span className="font-medium break-words">{document.originalFileName}</span>
                <DocumentOrigin document={document} />
                <span className="text-xs text-muted-foreground">
                  {formatDate(document.uploadedAtUtc.slice(0, 10), i18n.language)}
                  {' · '}
                  {documentSize(document.sizeBytes)}
                  {document.amount !== null
                    ? ` · ${document.amount.toLocaleString(i18n.language)} €`
                    : ''}
                </span>
                {document.notes ? (
                  <span className="text-sm text-muted-foreground break-words">
                    {document.notes}
                  </span>
                ) : null}
              </div>
              <div className="flex flex-wrap gap-2">
                <Button asChild variant="outline" size="sm">
                  <a
                    href={documentDownloadUrl(document.id)}
                    target="_blank"
                    rel="noreferrer"
                  >
                    {t('Documents_Action_Download')}
                  </a>
                </Button>
                {canOperate ? (
                  <>
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      onClick={() => unlink.mutate(document.id)}
                      disabled={unlink.isPending}
                    >
                      {t('Documents_Action_Unlink')}
                    </Button>
                    <Button
                      type="button"
                      variant="destructive"
                      size="sm"
                      onClick={() => setToDelete(document)}
                    >
                      {t('Documents_Action_Delete')}
                    </Button>
                  </>
                ) : null}
              </div>
            </li>
          ))}
        </ul>
      ) : null}

      {canOperate ? (
        <div className="flex flex-col gap-2">
          <input
            ref={input}
            id={`document-file-${target.kind}-${target.id}`}
            type="file"
            className="sr-only"
            accept="image/*,application/pdf"
            onChange={(event) => chooseFile(event.target.files?.[0])}
          />
          <Button
            type="button"
            variant="secondary"
            className="self-start"
            disabled={upload.isPending}
            onClick={() => input.current?.click()}
          >
            {upload.isPending ? t('Documents_Uploading') : t('Documents_Action_Add')}
          </Button>
          {fileError ? (
            <p role="alert" className="text-sm text-destructive">
              {fileError}
            </p>
          ) : null}
          {upload.isError ? (
            <p role="alert" className="text-sm text-destructive">
              {errorMessage(upload.error)}
            </p>
          ) : null}
        </div>
      ) : (
        <p className="text-sm text-muted-foreground">{t('Documents_ReadOnly')}</p>
      )}

      <ConfirmDialog
        open={toDelete !== null}
        onOpenChange={(open) => {
          if (!open) {
            setToDelete(null)
          }
        }}
        title={t('Documents_Delete_Title')}
        description={t('Documents_Delete_Description', {
          p0: toDelete?.originalFileName ?? '',
        })}
        confirmLabel={t('Documents_Action_Delete')}
        pending={remove.isPending}
        error={remove.isError ? errorMessage(remove.error) : null}
        onConfirm={() => {
          if (!toDelete) {
            return
          }

          remove.mutate(toDelete.id, {
            onSuccess: () => setToDelete(null),
          })
        }}
      />
    </div>
  )
}
