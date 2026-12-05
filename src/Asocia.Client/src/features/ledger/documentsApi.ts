import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import { api } from '@/api/client'

import { LedgerApiError, problemFrom } from './errors'
import type {
  SupportingDocument,
  SupportingDocumentList,
  SupportingDocumentProposal,
  SupportingDocumentProposalList,
} from './types'

async function readData<T>(
  response: Response,
  data: T | undefined,
  error: unknown,
): Promise<T> {
  if (!response.ok || data === undefined) {
    throw new LedgerApiError(await problemFrom(response, error), response.status)
  }

  return data
}

async function readEmpty(response: Response, error: unknown): Promise<void> {
  if (!response.ok) {
    throw new LedgerApiError(await problemFrom(response, error), response.status)
  }
}

export type DocumentTarget = { kind: 'bank' | 'cash'; id: number }

export type UploadDocumentInput = {
  file: File
  amount?: string
  date?: string
  notes?: string
  target?: DocumentTarget
}

export const documentsQueryKeys = {
  all: ['documents'] as const,
  pending: () => ['documents', 'pending'] as const,
  target: (target: DocumentTarget) => ['documents', 'target', target.kind, target.id] as const,
  proposals: (id: number) => ['documents', 'proposals', id] as const,
}

function useInvalidateDocuments() {
  const queryClient = useQueryClient()

  return async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: documentsQueryKeys.all }),
      queryClient.invalidateQueries({ queryKey: ['banking', 'movements'] }),
      queryClient.invalidateQueries({ queryKey: ['ledger', 'cash'] }),
    ])
  }
}

export function usePendingDocuments() {
  return useQuery({
    queryKey: documentsQueryKeys.pending(),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/documents/pending')

      return readData<SupportingDocumentList>(response, data, error)
    },
  })
}

export function useDocuments(target: DocumentTarget | null) {
  return useQuery({
    queryKey: documentsQueryKeys.target(target ?? { kind: 'bank', id: 0 }),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/documents', {
        params: {
          query:
            target?.kind === 'bank'
              ? { bankTransactionId: target.id }
              : { cashEntryId: target?.id },
        },
      })

      return readData<SupportingDocumentList>(response, data, error)
    },
    enabled: Boolean(target && target.id > 0),
  })
}

export function useDocumentProposals(id: number, enabled = true) {
  return useQuery({
    queryKey: documentsQueryKeys.proposals(id),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/documents/{id}/proposals', {
        params: { path: { id } },
      })

      return readData<SupportingDocumentProposalList>(response, data, error)
    },
    enabled: enabled && Number.isInteger(id) && id > 0,
  })
}

export function useUploadDocument() {
  const invalidate = useInvalidateDocuments()

  return useMutation({
    mutationFn: async (input: UploadDocumentInput) => {
      const { data, error, response } = await api.POST('/api/v1/documents', {
        // El contrato describe el campo del formulario; el cuerpo real es un
        // FormData con el fichero.
        body: {
          file: input.file.name,
          amount: input.amount ? Number(input.amount.replace(',', '.')) : null,
          date: input.date || null,
          notes: input.notes?.trim() || null,
          bankTransactionId:
            input.target?.kind === 'bank' ? input.target.id : null,
          cashEntryId: input.target?.kind === 'cash' ? input.target.id : null,
        },
        bodySerializer: () => {
          const form = new FormData()
          form.append('file', input.file)
          if (input.amount) {
            form.append('amount', input.amount.replace(',', '.'))
          }
          if (input.date) {
            form.append('date', input.date)
          }
          if (input.notes?.trim()) {
            form.append('notes', input.notes.trim())
          }
          if (input.target?.kind === 'bank') {
            form.append('bankTransactionId', String(input.target.id))
          }
          if (input.target?.kind === 'cash') {
            form.append('cashEntryId', String(input.target.id))
          }
          return form
        },
      })

      return readData<SupportingDocument>(response, data, error)
    },
    onSuccess: () => invalidate(),
  })
}

export type LinkDocumentInput = {
  id: number
  targetId: number
}

export function useLinkToBankTransaction() {
  const invalidate = useInvalidateDocuments()

  return useMutation({
    mutationFn: async ({ id, targetId }: LinkDocumentInput) => {
      const { data, error, response } = await api.POST(
        '/api/v1/documents/{id}/bank-transaction',
        {
          params: { path: { id } },
          body: { bankTransactionId: targetId },
        },
      )

      return readData<SupportingDocument>(response, data, error)
    },
    onSuccess: () => invalidate(),
  })
}

export function useLinkToCashEntry() {
  const invalidate = useInvalidateDocuments()

  return useMutation({
    mutationFn: async ({ id, targetId }: LinkDocumentInput) => {
      const { data, error, response } = await api.POST('/api/v1/documents/{id}/cash-entry', {
        params: { path: { id } },
        body: { cashEntryId: targetId },
      })

      return readData<SupportingDocument>(response, data, error)
    },
    onSuccess: () => invalidate(),
  })
}

export function useUnlinkDocument() {
  const invalidate = useInvalidateDocuments()

  return useMutation({
    mutationFn: async (id: number) => {
      const { data, error, response } = await api.POST('/api/v1/documents/{id}/unlink', {
        params: { path: { id } },
      })

      return readData<SupportingDocument>(response, data, error)
    },
    onSuccess: () => invalidate(),
  })
}

export function useDeleteDocument() {
  const invalidate = useInvalidateDocuments()

  return useMutation({
    mutationFn: async (id: number) => {
      const { error, response } = await api.DELETE('/api/v1/documents/{id}', {
        params: { path: { id } },
      })

      await readEmpty(response, error)
    },
    onSuccess: () => invalidate(),
  })
}

/** Fecha y concepto de una propuesta, para pintarla en una línea. */
export function proposalLabel(proposal: SupportingDocumentProposal): string {
  return `${proposal.date} · ${proposal.concept}`
}
