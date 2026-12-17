import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import { api } from '@/api/client'
import type { components } from '@/api/schema'
import { ApiProblemError } from '@/features/fees/useMyFees'

type Schemas = components['schemas']

export type FeeTypeSummaryResponse = Schemas['FeeTypeSummaryResponse']
export type FeeTypeListResponse = Schemas['FeeTypeListResponse']
export type FeeTypeResponse = Schemas['FeeTypeResponse']
export type FeeTypeRequest = Schemas['FeeTypeRequest']
export type FeeTypeAssignResponse = Schemas['FeeTypeAssignResponse']
export type FeeTypeOptionResponse = Schemas['FeeTypeOptionResponse']
export type FeeChargeListResponse = Schemas['FeeChargeListResponse']
export type FeeChargeResponse = Schemas['FeeChargeResponse']
export type FeeChargeTotalsResponse = Schemas['FeeChargeTotalsResponse']
export type FeeChargeCreateFormResponse = Schemas['FeeChargeCreateFormResponse']
export type FeeChargeGenerateFormResponse = Schemas['FeeChargeGenerateFormResponse']
export type FeeChargePaymentFormResponse = Schemas['FeeChargePaymentFormResponse']
export type MemberFeeChargesResponse = Schemas['MemberFeeChargesResponse']
export type FeeChargeCreateRequest = Schemas['FeeChargeCreateRequest']
export type FeeChargeGenerateRequest = Schemas['FeeChargeGenerateRequest']
export type FeePaymentRequest = Schemas['FeePaymentRequest']
export type ReceiptSummaryResponse = Schemas['ReceiptSummaryResponse']
export type ReceiptResponse = Schemas['ReceiptResponse']
export type ReceiptEmitPendingResponse = Schemas['ReceiptEmitPendingResponse']
export type PaymentMethod = Schemas['PaymentMethod']
export type FeeKind = Schemas['FeeKind']
export type FeePeriod = Schemas['FeePeriod']

/** Filtros de «Quién debe qué», los mismos que la página Razor. */
export type ChargeFilters = {
  status: string
  feeTypeId?: number
  year?: number
  member?: string
}

/**
 * Error de la API con el código estable y los códigos por campo de
 * `validation.failed`. Hereda de `ApiProblemError` para que las pantallas
 * compartan el mismo `errorCode`.
 */
export class FeesApiError extends ApiProblemError {
  readonly fields: Record<string, string[]>

  constructor(code: string, fields: Record<string, string[]> = {}) {
    super(code)
    this.name = 'FeesApiError'
    this.fields = fields
  }
}

type ApiProblemBody = { code?: string; errors?: Record<string, string[]> } | undefined

function toFeesError(error: ApiProblemBody, status: number): FeesApiError {
  if (error && typeof error.code === 'string') {
    return new FeesApiError(error.code, error.errors)
  }

  return new FeesApiError(`fees_${status}`)
}

/** Claves de TanStack Query por recurso del módulo. */
export const feesKeys = {
  root: ['fees'] as const,
  admin: ['fees', 'admin'] as const,
  types: (showAll: boolean) => ['fees', 'admin', 'types', showAll] as const,
  type: (id: number) => ['fees', 'admin', 'type', id] as const,
  charges: (filters: ChargeFilters) => ['fees', 'admin', 'charges', filters] as const,
  charge: (id: number) => ['fees', 'admin', 'charge', id] as const,
  chargeCreateForm: ['fees', 'admin', 'charge-create-form'] as const,
  generateForm: (params: {
    feeTypeId: number | null
    year: number | null
    periodStart: string | null
  }) => ['fees', 'admin', 'charge-generate-form', params] as const,
  paymentForm: (id: number) => ['fees', 'admin', 'payment-form', id] as const,
  memberCharges: (memberId: number) => ['fees', 'admin', 'member-charges', memberId] as const,
}

function invalidateFees(client: ReturnType<typeof useQueryClient>) {
  // `['fees']` cubre también «mis cuotas»: un pago o una anulación cambia
  // lo que ve el socio.
  void client.invalidateQueries({ queryKey: feesKeys.root })
}

// --- Tipos de cuota -------------------------------------------------------

async function fetchFeeTypes(showAll: boolean): Promise<FeeTypeListResponse> {
  const { data, error, response } = await api.GET('/api/v1/fee-types', {
    params: { query: showAll ? { show: 'all' } : {} },
  })

  if (!response.ok || !data) {
    throw toFeesError(error, response.status)
  }

  return data
}

async function fetchFeeType(id: number): Promise<FeeTypeResponse> {
  const { data, error, response } = await api.GET('/api/v1/fee-types/{id}', {
    params: { path: { id } },
  })

  if (!response.ok || !data) {
    throw toFeesError(error, response.status)
  }

  return data
}

export function useFeeTypes(showAll: boolean) {
  return useQuery({
    queryKey: feesKeys.types(showAll),
    queryFn: () => fetchFeeTypes(showAll),
  })
}

export function useFeeType(id: number | null) {
  return useQuery({
    queryKey: feesKeys.type(id ?? 0),
    queryFn: () => fetchFeeType(id as number),
    enabled: id !== null,
  })
}

export function useCreateFeeType() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (request: FeeTypeRequest): Promise<FeeTypeSummaryResponse> => {
      const { data, error, response } = await api.POST('/api/v1/fee-types', { body: request })
      if (!response.ok || !data) {
        throw toFeesError(error, response.status)
      }
      return data
    },
    onSuccess: () => invalidateFees(client),
  })
}

export function useUpdateFeeType(id: number) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (request: FeeTypeRequest): Promise<FeeTypeSummaryResponse> => {
      const { data, error, response } = await api.PUT('/api/v1/fee-types/{id}', {
        params: { path: { id } },
        body: request,
      })
      if (!response.ok || !data) {
        throw toFeesError(error, response.status)
      }
      return data
    },
    onSuccess: () => invalidateFees(client),
  })
}

export function useToggleFeeType() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (id: number): Promise<void> => {
      const { error, response } = await api.POST('/api/v1/fee-types/{id}/toggle-active', {
        params: { path: { id } },
      })
      if (!response.ok) {
        throw toFeesError(error, response.status)
      }
    },
    onSuccess: () => invalidateFees(client),
  })
}

export function useDeleteFeeType() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (id: number): Promise<void> => {
      const { error, response } = await api.DELETE('/api/v1/fee-types/{id}', {
        params: { path: { id } },
      })
      if (!response.ok) {
        throw toFeesError(error, response.status)
      }
    },
    onSuccess: () => invalidateFees(client),
  })
}

export function useAssignFeeType() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (id: number): Promise<FeeTypeAssignResponse> => {
      const { data, error, response } = await api.POST(
        '/api/v1/fee-types/{id}/assign-to-active-members',
        { params: { path: { id } } },
      )
      if (!response.ok || !data) {
        throw toFeesError(error, response.status)
      }
      return data
    },
    onSuccess: () => invalidateFees(client),
  })
}

// --- Cuotas ---------------------------------------------------------------

async function fetchFeeCharges(filters: ChargeFilters): Promise<FeeChargeListResponse> {
  const { data, error, response } = await api.GET('/api/v1/fee-charges', {
    params: {
      query: {
        status: filters.status,
        feeTypeId: filters.feeTypeId,
        year: filters.year,
        member: filters.member,
      },
    },
  })

  if (!response.ok || !data) {
    throw toFeesError(error, response.status)
  }

  return data
}

async function fetchFeeCharge(id: number): Promise<FeeChargeResponse> {
  const { data, error, response } = await api.GET('/api/v1/fee-charges/{id}', {
    params: { path: { id } },
  })

  if (!response.ok || !data) {
    throw toFeesError(error, response.status)
  }

  return data
}

async function fetchChargeCreateForm(): Promise<FeeChargeCreateFormResponse> {
  const { data, error, response } = await api.GET('/api/v1/fee-charges/create-form')

  if (!response.ok || !data) {
    throw toFeesError(error, response.status)
  }

  return data
}

async function fetchGenerateForm(params: {
  feeTypeId: number | null
  year: number | null
  periodStart: string | null
}): Promise<FeeChargeGenerateFormResponse> {
  const { data, error, response } = await api.GET('/api/v1/fee-charges/generate-form', {
    params: {
      query: {
        feeTypeId: params.feeTypeId ?? undefined,
        year: params.year ?? undefined,
        periodStart: params.periodStart ?? undefined,
      },
    },
  })

  if (!response.ok || !data) {
    throw toFeesError(error, response.status)
  }

  return data
}

async function fetchPaymentForm(id: number): Promise<FeeChargePaymentFormResponse> {
  const { data, error, response } = await api.GET('/api/v1/fee-charges/{id}/payment-form', {
    params: { path: { id } },
  })

  if (!response.ok || !data) {
    throw toFeesError(error, response.status)
  }

  return data
}

async function fetchMemberCharges(memberId: number): Promise<MemberFeeChargesResponse> {
  const { data, error, response } = await api.GET('/api/v1/fee-charges/by-member/{memberId}', {
    params: { path: { memberId } },
  })

  if (!response.ok || !data) {
    throw toFeesError(error, response.status)
  }

  return data
}

export function useFeeCharges(filters: ChargeFilters) {
  return useQuery({
    queryKey: feesKeys.charges(filters),
    queryFn: () => fetchFeeCharges(filters),
  })
}

export function useFeeCharge(id: number | null) {
  return useQuery({
    queryKey: feesKeys.charge(id ?? 0),
    queryFn: () => fetchFeeCharge(id as number),
    enabled: id !== null,
  })
}

export function useChargeCreateForm() {
  return useQuery({
    queryKey: feesKeys.chargeCreateForm,
    queryFn: fetchChargeCreateForm,
  })
}

export function useGenerateForm(params: {
  feeTypeId: number | null
  year: number | null
  periodStart: string | null
}) {
  return useQuery({
    queryKey: feesKeys.generateForm(params),
    queryFn: () => fetchGenerateForm(params),
  })
}

export function usePaymentForm(id: number | null) {
  return useQuery({
    queryKey: feesKeys.paymentForm(id ?? 0),
    queryFn: () => fetchPaymentForm(id as number),
    enabled: id !== null,
  })
}

export function useMemberCharges(memberId: number | null) {
  return useQuery({
    queryKey: feesKeys.memberCharges(memberId ?? 0),
    queryFn: () => fetchMemberCharges(memberId as number),
    enabled: memberId !== null,
  })
}

export function useCreateFeeCharge() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (request: FeeChargeCreateRequest): Promise<number> => {
      const { data, error, response } = await api.POST('/api/v1/fee-charges', { body: request })
      if (!response.ok || !data) {
        throw toFeesError(error, response.status)
      }
      return data.id
    },
    onSuccess: () => invalidateFees(client),
  })
}

export function useGenerateFeeCharges() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (request: FeeChargeGenerateRequest) => {
      const { data, error, response } = await api.POST('/api/v1/fee-charges/generate', {
        body: request,
      })
      if (!response.ok || !data) {
        throw toFeesError(error, response.status)
      }
      return data
    },
    onSuccess: () => invalidateFees(client),
  })
}

export function useCancelFeeCharge(id: number) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (reason: string): Promise<void> => {
      const { error, response } = await api.POST('/api/v1/fee-charges/{id}/cancel', {
        params: { path: { id } },
        body: { reason },
      })
      if (!response.ok) {
        throw toFeesError(error, response.status)
      }
    },
    onSuccess: () => invalidateFees(client),
  })
}

export function useRecordPayment(id: number) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (request: FeePaymentRequest): Promise<void> => {
      const { error, response } = await api.POST('/api/v1/fee-charges/{id}/payments', {
        params: { path: { id } },
        body: request,
      })
      if (!response.ok) {
        throw toFeesError(error, response.status)
      }
    },
    onSuccess: () => invalidateFees(client),
  })
}

export function useRemovePayment(id: number) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (paymentId: number): Promise<void> => {
      const { error, response } = await api.DELETE(
        '/api/v1/fee-charges/{id}/payments/{paymentId}',
        { params: { path: { id, paymentId } } },
      )
      if (!response.ok) {
        throw toFeesError(error, response.status)
      }
    },
    onSuccess: () => invalidateFees(client),
  })
}

export function useAnnulReceipt(receiptId: number) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (reason: string): Promise<void> => {
      const { error, response } = await api.POST('/api/v1/receipts/{id}/cancel', {
        params: { path: { id: receiptId } },
        body: { reason },
      })
      if (!response.ok) {
        throw toFeesError(error, response.status)
      }
    },
    onSuccess: () => invalidateFees(client),
  })
}

export function useEmitPendingReceipts() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (): Promise<ReceiptEmitPendingResponse> => {
      const { data, error, response } = await api.POST(
        '/api/v1/fee-charges/emit-pending-receipts',
      )
      if (!response.ok || !data) {
        throw toFeesError(error, response.status)
      }
      return data
    },
    onSuccess: () => invalidateFees(client),
  })
}

export function useUndoReconciliation(id: number) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async (paymentId: number): Promise<void> => {
      const { error, response } = await api.POST(
        '/api/v1/fee-charges/{id}/payments/{paymentId}/undo-reconciliation',
        { params: { path: { id, paymentId } } },
      )
      if (!response.ok) {
        throw toFeesError(error, response.status)
      }
    },
    onSuccess: () => invalidateFees(client),
  })
}
