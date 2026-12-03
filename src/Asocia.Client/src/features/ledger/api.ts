import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import { api } from '@/api/client'

import { LedgerApiError, problemFrom } from './errors'
import type {
  AccountStatement,
  CashAccount,
  CashAccountList,
  CashAccountRequest,
  CashBookPage,
  CashEntry,
  CashEntryCreateRequest,
  CashEntryEdit,
  CashEntryUpdateRequest,
  CashFeeMemberSearch,
  CashFeePayment,
  CashFeePaymentRequest,
  CategoryRuleList,
  ClassificationQueue,
  ClassifiedMovements,
  LedgerCategory,
  LedgerCategoryCreateRequest,
  LedgerCategoryKind,
  LedgerCategoryList,
  LedgerCategoryUpdateRequest,
  LedgerMovementKind,
  RuleScope,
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

export type CashFilters = {
  accountId?: number
  month?: string
  from?: string
  to?: string
  categoryId?: number
}

export type ClassifyFilters = {
  accountId?: number
  kind: LedgerMovementKind
  page: number
}

export type MovementsFilters = {
  year?: number
  categoryId?: number
}

export type StatementFilters = {
  from?: string
  to?: string
  range?: 'year' | 'previous' | 'last12'
}

export const ledgerQueryKeys = {
  all: ['ledger'] as const,
  cashAccounts: () => ['ledger', 'cash-accounts'] as const,
  cashAccount: (id: number) => ['ledger', 'cash-accounts', id] as const,
  cash: (filters: CashFilters) => ['ledger', 'cash', filters] as const,
  cashEntry: (id: number) => ['ledger', 'cash', 'entry', id] as const,
  feeMembers: (query: string) => ['ledger', 'cash', 'fee-members', query] as const,
  categories: () => ['ledger', 'categories'] as const,
  category: (id: number) => ['ledger', 'categories', id] as const,
  rules: () => ['ledger', 'rules'] as const,
  classify: (filters: ClassifyFilters) => ['ledger', 'classify', filters] as const,
  movements: (filters: MovementsFilters) => ['ledger', 'movements', filters] as const,
  statement: (filters: StatementFilters) => ['ledger', 'statement', filters] as const,
}

function useInvalidateLedger() {
  const queryClient = useQueryClient()
  return () => queryClient.invalidateQueries({ queryKey: ledgerQueryKeys.all })
}

// --- Cajas de efectivo -----------------------------------------------------

export function useCashAccounts() {
  return useQuery({
    queryKey: ledgerQueryKeys.cashAccounts(),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/cash-accounts')

      return readData<CashAccountList>(response, data, error)
    },
  })
}

export function useCashAccount(id: number) {
  return useQuery({
    queryKey: ledgerQueryKeys.cashAccount(id),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/cash-accounts/{id}', {
        params: { path: { id } },
      })

      return readData<CashAccount>(response, data, error)
    },
    enabled: Number.isInteger(id) && id > 0,
  })
}

export type CashAccountInput = {
  name: string
  openingBalance: number
  openingDate: string
  isActive: boolean
}

export function useCreateCashAccount() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (input: CashAccountInput) => {
      const body: CashAccountRequest = input
      const { data, error, response } = await api.POST('/api/v1/cash-accounts', { body })

      return readData<CashAccount>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useUpdateCashAccount(id: number) {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (input: CashAccountInput) => {
      const body: CashAccountRequest = input
      const { data, error, response } = await api.PUT('/api/v1/cash-accounts/{id}', {
        params: { path: { id } },
        body,
      })

      return readData<CashAccount>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useToggleCashAccount() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (id: number) => {
      const { error, response } = await api.POST('/api/v1/cash-accounts/{id}/toggle-active', {
        params: { path: { id } },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

// --- Apuntes de caja -------------------------------------------------------

export function useCashBook(filters: CashFilters) {
  return useQuery({
    queryKey: ledgerQueryKeys.cash(filters),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/cash-entries', {
        params: {
          query: {
            cashAccountId: filters.accountId,
            month: filters.month,
            from: filters.from,
            to: filters.to,
            categoryId: filters.categoryId,
          },
        },
      })

      return readData<CashBookPage>(response, data, error)
    },
  })
}

export function useCashEntry(id: number, enabled = true) {
  return useQuery({
    queryKey: ledgerQueryKeys.cashEntry(id),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/cash-entries/{id}', {
        params: { path: { id } },
      })

      return readData<CashEntryEdit>(response, data, error)
    },
    enabled: enabled && Number.isInteger(id) && id > 0,
  })
}

export function useCreateCashEntry() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (body: CashEntryCreateRequest) => {
      const { data, error, response } = await api.POST('/api/v1/cash-entries', { body })

      return readData<CashEntry>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useUpdateCashEntry(id: number) {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (body: CashEntryUpdateRequest) => {
      const { data, error, response } = await api.PUT('/api/v1/cash-entries/{id}', {
        params: { path: { id } },
        body,
      })

      return readData<CashEntry>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useDeleteCashEntry() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (id: number) => {
      const { error, response } = await api.DELETE('/api/v1/cash-entries/{id}', {
        params: { path: { id } },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function useFeeMembers(query: string, enabled: boolean) {
  return useQuery({
    queryKey: ledgerQueryKeys.feeMembers(query),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/cash-entries/fee-members', {
        params: { query: { q: query.trim() || undefined } },
      })

      return readData<CashFeeMemberSearch>(response, data, error)
    },
    enabled,
  })
}

export function useRecordFeePayment() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (body: CashFeePaymentRequest) => {
      const { data, error, response } = await api.POST('/api/v1/cash-entries/fee-payments', {
        body,
      })

      return readData<CashFeePayment>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

// --- Categorías ------------------------------------------------------------

export function useCategories() {
  return useQuery({
    queryKey: ledgerQueryKeys.categories(),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/ledger-categories')

      return readData<LedgerCategoryList>(response, data, error)
    },
  })
}

export function useCategory(id: number, enabled = true) {
  return useQuery({
    queryKey: ledgerQueryKeys.category(id),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/ledger-categories/{id}', {
        params: { path: { id } },
      })

      return readData<LedgerCategory>(response, data, error)
    },
    enabled: enabled && Number.isInteger(id) && id > 0,
  })
}

export type CategoryCreateInput = {
  name: string
  kind: LedgerCategoryKind
  sortOrder?: number
  isActive: boolean
}

export function useCreateCategory() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (input: CategoryCreateInput) => {
      const body: LedgerCategoryCreateRequest = {
        name: input.name,
        kind: input.kind,
        sortOrder: input.sortOrder ?? null,
        isActive: input.isActive,
      }
      const { data, error, response } = await api.POST('/api/v1/ledger-categories', { body })

      return readData<LedgerCategory>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export type CategoryUpdateInput = {
  name: string
  sortOrder?: number
  isActive: boolean
}

export function useUpdateCategory(id: number) {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (input: CategoryUpdateInput) => {
      const body: LedgerCategoryUpdateRequest = {
        name: input.name,
        sortOrder: input.sortOrder ?? null,
        isActive: input.isActive,
      }
      const { data, error, response } = await api.PUT('/api/v1/ledger-categories/{id}', {
        params: { path: { id } },
        body,
      })

      return readData<LedgerCategory>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useToggleCategory() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (id: number) => {
      const { error, response } = await api.POST('/api/v1/ledger-categories/{id}/toggle-active', {
        params: { path: { id } },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

// --- Reglas aprendidas -----------------------------------------------------

export function useRules() {
  return useQuery({
    queryKey: ledgerQueryKeys.rules(),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/category-rules')

      return readData<CategoryRuleList>(response, data, error)
    },
  })
}

export function useChangeRuleCategory() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async ({ id, categoryId }: { id: number; categoryId: number }) => {
      const { error, response } = await api.PUT('/api/v1/category-rules/{id}/category', {
        params: { path: { id } },
        body: { categoryId },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function useDeleteRule() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (id: number) => {
      const { error, response } = await api.DELETE('/api/v1/category-rules/{id}', {
        params: { path: { id } },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

// --- Clasificar y movimientos ---------------------------------------------

export function useClassification(filters: ClassifyFilters) {
  return useQuery({
    queryKey: ledgerQueryKeys.classify(filters),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/ledger-movements/pending', {
        params: {
          query: {
            accountId: filters.accountId,
            kind: filters.kind,
            pageNumber: filters.page,
          },
        },
      })

      return readData<ClassificationQueue>(response, data, error)
    },
  })
}

export function useClassifyMovement() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async ({
      id,
      categoryId,
      learn,
    }: {
      id: number
      categoryId: number
      learn: RuleScope
    }) => {
      const { error, response } = await api.POST('/api/v1/ledger-movements/{id}/classify', {
        params: { path: { id } },
        body: { categoryId, learn },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function useUnclassifyMovement() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (id: number) => {
      const { error, response } = await api.POST('/api/v1/ledger-movements/{id}/unclassify', {
        params: { path: { id } },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function useApplySuggestions() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async () => {
      const { data, error, response } = await api.POST(
        '/api/v1/ledger-movements/classify-suggestions',
        {},
      )

      return readData<{ classified: number }>(response, data, error)
    },
    onSuccess: invalidate,
  })
}

export function useLedgerMovements(filters: MovementsFilters) {
  return useQuery({
    queryKey: ledgerQueryKeys.movements(filters),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/ledger-movements', {
        params: {
          query: {
            year: filters.year,
            categoryId: filters.categoryId,
          },
        },
      })

      return readData<ClassifiedMovements>(response, data, error)
    },
  })
}

export function useChangeMovementCategory() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async ({ id, categoryId }: { id: number; categoryId: number }) => {
      const { error, response } = await api.PUT('/api/v1/ledger-movements/{id}/category', {
        params: { path: { id } },
        body: { categoryId },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

export function useRemoveMovementCategory() {
  const invalidate = useInvalidateLedger()
  return useMutation({
    mutationFn: async (id: number) => {
      const { error, response } = await api.DELETE('/api/v1/ledger-movements/{id}/category', {
        params: { path: { id } },
      })

      await readEmpty(response, error)
    },
    onSuccess: invalidate,
  })
}

// --- Estado de cuentas -----------------------------------------------------

export function useAccountStatement(filters: StatementFilters) {
  return useQuery({
    queryKey: ledgerQueryKeys.statement(filters),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/account-statement', {
        params: {
          query: {
            from: filters.from,
            to: filters.to,
            range: filters.range,
          },
        },
      })

      return readData<AccountStatement>(response, data, error)
    },
  })
}
