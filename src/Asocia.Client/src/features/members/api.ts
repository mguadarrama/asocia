import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import { api } from '@/api/client'
import { readProblem, type ProblemDetails } from '@/api/errors'

import {
  MEMBER_LIST_PAGE_SIZE,
  type CapitalEntry,
  type CapitalEntryInput,
  type CapitalOverview,
  type MemberAnonymizeRequest,
  type MemberCapital,
  type MemberCreateForm,
  type MemberDetails,
  type MemberEditForm,
  type MemberHistory,
  type MemberImportCommit,
  type MemberImportPreview,
  type MemberInput,
  type MemberLeaveForm,
  type MemberLeaveRequest,
  type MemberList,
  type MemberListStatus,
  type MemberRejoinForm,
  type MemberRejoinRequest,
  type MemberSummary,
} from './types'

export type MemberListParams = {
  search: string
  status: MemberListStatus
  page: number
}

// Error de la API con el ProblemDetails completo: las pantallas necesitan el
// código (para traducirlo) y los errores por campo de validation.failed.
export class MemberApiError extends Error {
  readonly problem: ProblemDetails | null

  readonly status: number

  constructor(problem: ProblemDetails | null, status: number) {
    super(problem?.code ?? `members_${status}`)
    this.name = 'MemberApiError'
    this.problem = problem
    this.status = status
  }
}

function isProblem(value: unknown): value is ProblemDetails {
  return (
    Boolean(value) &&
    typeof value === 'object' &&
    typeof (value as ProblemDetails).code === 'string'
  )
}

async function problemFrom(response: Response, error: unknown): Promise<ProblemDetails | null> {
  if (isProblem(error)) {
    return error
  }

  return readProblem(response)
}

async function readData<T>(
  response: Response,
  data: T | undefined,
  error: unknown,
): Promise<T> {
  if (!response.ok || data === undefined) {
    throw new MemberApiError(await problemFrom(response, error), response.status)
  }

  return data
}

async function readEmpty(response: Response, error: unknown): Promise<void> {
  if (!response.ok) {
    throw new MemberApiError(await problemFrom(response, error), response.status)
  }
}

// --- Capital social (cooperativas) ---

export function useMemberCapital(id: number, enabled = true) {
  return useQuery({
    queryKey: memberQueryKeys.capital(id),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/members/{id}/capital', {
        params: { path: { id } },
      })

      return readData<MemberCapital>(response, data, error)
    },
    enabled: enabled && Number.isInteger(id) && id > 0,
  })
}

/** El saldo de cada socio, para la columna de la lista. Solo cooperativas. */
export function useCapitalOverview(enabled = true) {
  return useQuery({
    queryKey: memberQueryKeys.capitalOverview(),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/capital')

      return readData<CapitalOverview>(response, data, error)
    },
    enabled,
  })
}

export function useAddCapitalEntry(id: number) {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async (input: CapitalEntryInput) => {
      const { data, error, response } = await api.POST('/api/v1/members/{id}/capital', {
        params: { path: { id } },
        body: input,
      })

      return readData<CapitalEntry>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useUpdateCapitalEntry(id: number) {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async (input: CapitalEntryInput & { entryId: number }) => {
      const { entryId, ...body } = input
      const { data, error, response } = await api.PUT(
        '/api/v1/members/{id}/capital/{entryId}',
        {
          params: { path: { id, entryId } },
          body,
        },
      )

      return readData<CapitalEntry>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useDeleteCapitalEntry(id: number) {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async (entryId: number) => {
      const { error, response } = await api.DELETE(
        '/api/v1/members/{id}/capital/{entryId}',
        { params: { path: { id, entryId } } },
      )

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export const memberQueryKeys = {
  all: ['members'] as const,
  list: (params: MemberListParams) => ['members', 'list', params] as const,
  details: (id: number) => ['members', 'details', id] as const,
  history: (id: number) => ['members', 'history', id] as const,
  createForm: () => ['members', 'create-form'] as const,
  editForm: (id: number) => ['members', 'edit-form', id] as const,
  leaveForm: (id: number, leftOn: string | undefined) =>
    ['members', 'leave-form', id, leftOn ?? null] as const,
  rejoinForm: (id: number) => ['members', 'rejoin-form', id] as const,
  capital: (id: number) => ['members', 'capital', id] as const,
  capitalOverview: () => ['members', 'capital', 'overview'] as const,
}

function useInvalidateMembers() {
  const queryClient = useQueryClient()
  return () => queryClient.invalidateQueries({ queryKey: memberQueryKeys.all })
}

export function useMembersList(params: MemberListParams) {
  return useQuery({
    queryKey: memberQueryKeys.list(params),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/members', {
        params: {
          query: {
            search: params.search.trim() || undefined,
            status: params.status,
            page: params.page,
            pageSize: MEMBER_LIST_PAGE_SIZE,
          },
        },
      })

      return readData<MemberList>(response, data, error)
    },
  })
}

export function useMemberDetails(id: number) {
  return useQuery({
    queryKey: memberQueryKeys.details(id),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/members/{id}', {
        params: { path: { id } },
      })

      return readData<MemberDetails>(response, data, error)
    },
    enabled: Number.isInteger(id) && id > 0,
  })
}

export function useMemberHistory(id: number, enabled: boolean) {
  return useQuery({
    queryKey: memberQueryKeys.history(id),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/members/{id}/history', {
        params: { path: { id } },
      })

      return readData<MemberHistory>(response, data, error)
    },
    enabled: enabled && Number.isInteger(id) && id > 0,
  })
}

export function useCreateForm(enabled = true) {
  return useQuery({
    queryKey: memberQueryKeys.createForm(),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/members/new')

      return readData<MemberCreateForm>(response, data, error)
    },
    enabled,
  })
}

export function useEditForm(id: number, enabled = true) {
  return useQuery({
    queryKey: memberQueryKeys.editForm(id),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/members/{id}/edit-form', {
        params: { path: { id } },
      })

      return readData<MemberEditForm>(response, data, error)
    },
    enabled: enabled && Number.isInteger(id) && id > 0,
  })
}

export function useLeaveForm(id: number, leftOn: string | undefined, enabled: boolean) {
  return useQuery({
    queryKey: memberQueryKeys.leaveForm(id, leftOn),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/members/{id}/leave-form', {
        params: {
          path: { id },
          query: { leftOn: leftOn || undefined },
        },
      })

      return readData<MemberLeaveForm>(response, data, error)
    },
    enabled: enabled && Number.isInteger(id) && id > 0,
  })
}

export function useRejoinForm(id: number, enabled: boolean) {
  return useQuery({
    queryKey: memberQueryKeys.rejoinForm(id),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/members/{id}/rejoin-form', {
        params: { path: { id } },
      })

      return readData<MemberRejoinForm>(response, data, error)
    },
    enabled: enabled && Number.isInteger(id) && id > 0,
  })
}

export function useCreateMember() {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async (input: MemberInput) => {
      const { data, error, response } = await api.POST('/api/v1/members', {
        body: input,
      })

      return readData<MemberSummary>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useUpdateMember(id: number) {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async (input: MemberInput) => {
      const { data, error, response } = await api.PUT('/api/v1/members/{id}', {
        params: { path: { id } },
        body: input,
      })

      return readData<MemberSummary>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

// La baja avisa en el onSuccess del propio useMutation, no en el callback de
// `mutate`: la invalidación refresca la ficha, que deja de ofrecer la baja y
// desmonta el diálogo, y en ese caso TanStack Query ya no ejecuta los
// callbacks pasados a `mutate`. Por eso el aviso «Baja registrada.» se perdía
// aunque la baja se hubiera guardado (tarea 240).
export function useLeaveMember(id: number, onLeft?: () => void) {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async (body: MemberLeaveRequest) => {
      const { error, response } = await api.POST('/api/v1/members/{id}/leave', {
        params: { path: { id } },
        body,
      })

      await readEmpty(response, error)
    },
    onSuccess: async () => {
      onLeft?.()
      await invalidate()
    },
  })
}

export function useUpdateLeave(id: number) {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async (body: MemberLeaveRequest) => {
      const { error, response } = await api.PUT('/api/v1/members/{id}/leave', {
        params: { path: { id } },
        body,
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function useRejoinMember(id: number) {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async (body: MemberRejoinRequest) => {
      const { error, response } = await api.POST('/api/v1/members/{id}/rejoin', {
        params: { path: { id } },
        body,
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function useInviteMember(id: number) {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async () => {
      const { data, error, response } = await api.POST('/api/v1/members/{id}/invitations', {
        params: { path: { id } },
      })

      return readData<{ sent: boolean }>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useInviteNeverLoggedIn() {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async () => {
      const { data, error, response } = await api.POST('/api/v1/members/invitations')

      return readData<{ sent: number }>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useConvertMember(id: number) {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async () => {
      const { error, response } = await api.POST(
        '/api/v1/members/{id}/convert-to-system-account',
        { params: { path: { id } } },
      )

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

/**
 * Cambia solo el email de una persona con cargo.
 */
export function useChangeMemberEmail(id: number) {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async (email: string) => {
      const { error, response } = await api.PUT('/api/v1/members/{id}/email', {
        params: { path: { id } },
        body: { email },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function useAnonymizeMember(id: number) {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async (body: MemberAnonymizeRequest) => {
      const { error, response } = await api.POST('/api/v1/members/{id}/anonymize', {
        params: { path: { id } },
        body,
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function usePreviewImport() {
  return useMutation({
    mutationFn: async (file: File) => {
      const { data, error, response } = await api.POST('/api/v1/members/imports/preview', {
        // El tipo del contrato describe el campo del formulario; el cuerpo
        // real es un FormData con el fichero.
        body: { file: file.name },
        bodySerializer: () => {
          const form = new FormData()
          form.append('file', file)
          return form
        },
      })

      return readData<MemberImportPreview>(response, data, error)
    },
  })
}

export function useCommitImport() {
  const invalidate = useInvalidateMembers()
  return useMutation({
    mutationFn: async (token: string) => {
      const { data, error, response } = await api.POST(
        '/api/v1/members/imports/{token}/commit',
        { params: { path: { token } } },
      )

      return readData<MemberImportCommit>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

function filenameFrom(response: Response, fallback: string): string {
  const disposition = response.headers.get('content-disposition') ?? ''
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition)
  if (!match) {
    return fallback
  }

  try {
    return decodeURIComponent(match[1])
  } catch {
    return match[1]
  }
}

function saveBlob(blob: Blob, filename: string): void {
  if (typeof URL.createObjectURL !== 'function') {
    // jsdom no implementa createObjectURL; en el navegador sí.
    return
  }

  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = filename
  link.rel = 'noopener'
  document.body.append(link)
  link.click()
  link.remove()
  // Revocar en el siguiente turno: algunos navegadores cancelan la descarga
  // si la URL desaparece en el mismo instante del clic.
  window.setTimeout(() => URL.revokeObjectURL(url), 0)
}

export async function downloadMembersCsv(
  params: Pick<MemberListParams, 'search' | 'status'>,
): Promise<void> {
  const { data, error, response } = await api.GET('/api/v1/members/export', {
    params: {
      query: {
        search: params.search.trim() || undefined,
        status: params.status,
      },
    },
    parseAs: 'blob',
  })

  if (!response.ok || !data) {
    throw new MemberApiError(await problemFrom(response, error), response.status)
  }

  saveBlob(data, filenameFrom(response, 'socios.csv'))
}

export async function downloadImportSample(): Promise<void> {
  const { data, error, response } = await api.GET('/api/v1/members/import-sample', {
    parseAs: 'blob',
  })

  if (!response.ok || !data) {
    throw new MemberApiError(await problemFrom(response, error), response.status)
  }

  saveBlob(data, filenameFrom(response, 'socios-ejemplo.csv'))
}
