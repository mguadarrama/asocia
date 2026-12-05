import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import { api } from '@/api/client'
import { readProblem, type ProblemDetails } from '@/api/errors'
import { meQueryKey } from '@/api/me'
import type { components } from '@/api/schema'
import { publicSettingsQueryKey } from '@/api/settings'

type Schemas = components['schemas']

export type Settings = Schemas['SettingsResponse']
export type SettingsUpdate = Schemas['SettingsUpdateRequest']
export type TimeZone = Schemas['TimeZoneResponse']
export type AssociationCulture = Schemas['AssociationCulture']
export type EntityKind = Schemas['EntityKind']
export type AppRole = Schemas['AppRole']
export type RoleHolder = Schemas['RoleHolderResponse']
export type Roles = Schemas['RolesResponse']
export type SystemAccount = Schemas['SystemAccountResponse']
export type SystemAccountCreate = Schemas['SystemAccountCreateRequest']
export type Privacy = Schemas['PrivacyResponse']
export type PrivacyCandidate = Schemas['PrivacyCandidateResponse']
export type PrivacyAnonymized = Schemas['PrivacyAnonymizedResponse']
export type Outbox = Schemas['OutboxResponse']
export type OutboxFailed = Schemas['OutboxFailedResponse']
export type OutboxRetry = Schemas['OutboxRetryResponse']
export type AuditList = Schemas['AuditListResponse']
export type AuditEntry = Schemas['AuditEntryResponse']
export type InboxStatus = Schemas['InboxStatusResponse']

// Error de la API con el ProblemDetails completo: las pantallas necesitan el
// código (para traducirlo), el detalle de confirmation_mismatch y los errores
// por campo de validation.failed.
export class SettingsApiError extends Error {
  readonly problem: ProblemDetails | null

  readonly status: number

  constructor(problem: ProblemDetails | null, status: number) {
    super(problem?.code ?? `settings_${status}`)
    this.name = 'SettingsApiError'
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
    throw new SettingsApiError(await problemFrom(response, error), response.status)
  }

  return data
}

async function readEmpty(response: Response, error: unknown): Promise<void> {
  if (!response.ok) {
    throw new SettingsApiError(await problemFrom(response, error), response.status)
  }
}

/** Claves de TanStack Query por recurso del módulo. */
export const settingsKeys = {
  root: ['settings'] as const,
  admin: ['settings', 'admin'] as const,
  details: ['settings', 'admin', 'details'] as const,
  rolesRoot: ['settings', 'admin', 'roles'] as const,
  roles: (query: string) => ['settings', 'admin', 'roles', query] as const,
  privacy: ['settings', 'admin', 'privacy'] as const,
  outbox: ['settings', 'admin', 'outbox'] as const,
  audit: (page: number) => ['settings', 'admin', 'audit', page] as const,
  inbox: ['settings', 'admin', 'inbox'] as const,
}

function useInvalidateSettings() {
  const queryClient = useQueryClient()
  return () => {
    queryClient.invalidateQueries({ queryKey: settingsKeys.details })
    queryClient.invalidateQueries({ queryKey: publicSettingsQueryKey })
  }
}

/** Ajustes de la asociación (solo Admin). */
export function useSettings() {
  return useQuery({
    queryKey: settingsKeys.details,
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/settings')
      return readData<Settings>(response, data, error)
    },
  })
}

export function useSaveSettings() {
  const invalidate = useInvalidateSettings()
  return useMutation({
    mutationFn: async (body: SettingsUpdate) => {
      const { error, response } = await api.PUT('/api/v1/settings', { body })
      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

/** El logo se sube aparte de los demás ajustes: multipart con el campo `logo`. */
export function useUploadLogo() {
  const invalidate = useInvalidateSettings()
  return useMutation({
    mutationFn: async (file: File) => {
      const { error, response } = await api.PUT('/api/v1/settings/logo', {
        // El contrato describe el campo del formulario; el cuerpo real es un
        // FormData con el fichero.
        body: { logo: file.name },
        bodySerializer: () => {
          const form = new FormData()
          form.append('logo', file)
          return form
        },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function useRoles(query: string) {
  return useQuery({
    queryKey: settingsKeys.roles(query),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/roles', {
        params: { query: { query: query.trim() || undefined } },
      })

      return readData<Roles>(response, data, error)
    },
  })
}

function useInvalidateRoles() {
  const queryClient = useQueryClient()
  return () => {
    queryClient.invalidateQueries({ queryKey: settingsKeys.rolesRoot })
    // Un cambio de roles cierra sesiones y cambia lo que puede ver el socio.
    queryClient.invalidateQueries({ queryKey: meQueryKey })
  }
}

export function useUpdateRoles() {
  const invalidate = useInvalidateRoles()
  return useMutation({
    mutationFn: async ({ memberId, roles }: { memberId: number; roles: AppRole[] }) => {
      const { error, response } = await api.PUT('/api/v1/roles/{memberId}', {
        params: { path: { memberId } },
        body: { roles },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function useCreateSystemAccount() {
  const invalidate = useInvalidateRoles()
  return useMutation({
    mutationFn: async (body: SystemAccountCreate) => {
      const { data, error, response } = await api.POST('/api/v1/roles/system-accounts', {
        body,
      })

      return readData<Schemas['SystemAccountCreatedResponse']>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useSetSystemAccountActive() {
  const invalidate = useInvalidateRoles()
  return useMutation({
    mutationFn: async ({ memberId, active }: { memberId: number; active: boolean }) => {
      const { error, response } = active
        ? await api.POST('/api/v1/roles/system-accounts/{memberId}/activate', {
            params: { path: { memberId } },
          })
        : await api.POST('/api/v1/roles/system-accounts/{memberId}/deactivate', {
            params: { path: { memberId } },
          })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function useDeleteSystemAccount() {
  const invalidate = useInvalidateRoles()
  return useMutation({
    mutationFn: async (memberId: number) => {
      const { error, response } = await api.DELETE('/api/v1/roles/system-accounts/{memberId}', {
        params: { path: { memberId } },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function usePrivacy() {
  return useQuery({
    queryKey: settingsKeys.privacy,
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/privacy')
      return readData<Privacy>(response, data, error)
    },
  })
}

export function useSavePrivacyNotice() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (privacyNotice: string) => {
      const { error, response } = await api.PUT('/api/v1/privacy/notice', {
        body: { privacyNotice },
      })

      await readEmpty(response, error)
    },
    onSuccess: () =>
      queryClient.invalidateQueries({ queryKey: settingsKeys.privacy }),
  })
}

function useInvalidateAfterAnonymize() {
  const queryClient = useQueryClient()
  return () => {
    queryClient.invalidateQueries({ queryKey: settingsKeys.privacy })
    // La ficha anonimizada cambia para Socios y para sus cuotas.
    queryClient.invalidateQueries({ queryKey: ['members'] })
    queryClient.invalidateQueries({ queryKey: ['fees'] })
  }
}

export function useAnonymizeCandidate() {
  const invalidate = useInvalidateAfterAnonymize()
  return useMutation({
    mutationFn: async ({ memberId, confirmation }: { memberId: number; confirmation: string }) => {
      const { data, error, response } = await api.POST(
        '/api/v1/privacy/candidates/{memberId}/anonymize',
        {
          params: { path: { memberId } },
          body: { confirmation },
        },
      )

      return readData<PrivacyAnonymized>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useAnonymizeAll() {
  const invalidate = useInvalidateAfterAnonymize()
  return useMutation({
    mutationFn: async (confirmation: string) => {
      const { data, error, response } = await api.POST('/api/v1/privacy/anonymize-all', {
        body: { confirmation },
      })

      return readData<PrivacyAnonymized>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

/** Estado del buzon de justificantes (solo Admin). */
export function useInboxStatus(enabled = true) {
  return useQuery({
    queryKey: settingsKeys.inbox,
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/settings/inbox')
      return readData<InboxStatus>(response, data, error)
    },
    enabled,
  })
}

export function useOutbox() {
  return useQuery({
    queryKey: settingsKeys.outbox,
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/email/outbox')
      return readData<Outbox>(response, data, error)
    },
  })
}

export function useRetryFailedEmails() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async () => {
      const { data, error, response } = await api.POST('/api/v1/email/outbox/retry')
      return readData<OutboxRetry>(response, data, error)
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: settingsKeys.outbox }),
  })
}

/** Registro de auditoria (Presidente y Admin): de lo mas reciente a lo mas antiguo. */
export function useAudit(page: number) {
  return useQuery({
    queryKey: settingsKeys.audit(page),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/audit', {
        params: { query: { page } },
      })
      return readData<AuditList>(response, data, error)
    },
  })
}
