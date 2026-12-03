import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import { api } from '@/api/client'
import { readProblem, type ProblemDetails } from '@/api/errors'

import type {
  BankAccountDetails,
  BankAccountList,
  BankAccountSummary,
  BankMovementKind,
  BankMovementList,
  BankStatementImport,
  BankStatementImportList,
  BankTransactionStatus,
  ReconcileBulkConfirm,
  ReconcileConfirmRequest,
  ReconcileDone,
  ReconcileList,
  ReconcileMemberSearch,
} from './types'

// Error de la API con el ProblemDetails completo: las pantallas necesitan el
// código (para traducirlo), los errores por campo y, al importar, la fila.
export class BankingApiError extends Error {
  readonly problem: ProblemDetails | null

  readonly status: number

  // La API añade `row` a los errores de formato de extracto.
  readonly row: number | null

  constructor(problem: ProblemDetails | null, status: number) {
    super(problem?.code ?? `banking_${status}`)
    this.name = 'BankingApiError'
    this.problem = problem
    this.status = status
    const candidate = problem as unknown as { row?: unknown } | null
    this.row = typeof candidate?.row === 'number' ? (candidate as { row: number }).row : null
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
    throw new BankingApiError(await problemFrom(response, error), response.status)
  }

  return data
}

async function readEmpty(response: Response, error: unknown): Promise<void> {
  if (!response.ok) {
    throw new BankingApiError(await problemFrom(response, error), response.status)
  }
}

export type MovementQueryParams = {
  accountId?: number
  kind: BankMovementKind
  status?: BankTransactionStatus
  search: string
  from: string
  to: string
  page: number
}

export type ReconcileQueryParams = {
  accountId?: number
  page: number
}

export const bankingQueryKeys = {
  all: ['banking'] as const,
  accounts: () => ['banking', 'accounts'] as const,
  account: (id: number) => ['banking', 'accounts', id] as const,
  imports: () => ['banking', 'imports'] as const,
  movements: (params: MovementQueryParams) => ['banking', 'movements', params] as const,
  reconcile: (params: ReconcileQueryParams) => ['banking', 'reconcile', params] as const,
  memberSearch: (
    transactionId: number,
    query: string,
    accountId: number | undefined,
    page: number,
  ) => ['banking', 'reconcile', 'members', transactionId, query, accountId, page] as const,
}

function useInvalidateBanking() {
  const queryClient = useQueryClient()
  return (keys: readonly unknown[]) =>
    queryClient.invalidateQueries({ queryKey: keys })
}

export function useBankAccounts(enabled = true) {
  return useQuery({
    queryKey: bankingQueryKeys.accounts(),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/bank-accounts')

      return readData<BankAccountList>(response, data, error)
    },
    enabled,
  })
}

export function useBankAccount(id: number) {
  return useQuery({
    queryKey: bankingQueryKeys.account(id),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/bank-accounts/{id}', {
        params: { path: { id } },
      })

      return readData<BankAccountDetails>(response, data, error)
    },
    enabled: Number.isInteger(id) && id > 0,
  })
}

export function useRenameBankAccount(id: number) {
  const invalidate = useInvalidateBanking()
  return useMutation({
    mutationFn: async (displayName: string) => {
      const { error, response } = await api.PUT('/api/v1/bank-accounts/{id}', {
        params: { path: { id } },
        body: { displayName },
      })

      await readEmpty(response, error)
    },
    onSuccess: async () => {
      await invalidate(bankingQueryKeys.accounts())
    },
  })
}

export function useBankImports() {
  return useQuery({
    queryKey: bankingQueryKeys.imports(),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/bank-statements')

      return readData<BankStatementImportList>(response, data, error)
    },
  })
}

export type ImportStatementInput = {
  file: File
  accountId?: number
  fromDate: string
  toDate: string
}

export function useImportStatement() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (input: ImportStatementInput) => {
      const { data, error, response } = await api.POST('/api/v1/bank-statements', {
        // El contrato describe el campo del formulario; el cuerpo real es un
        // FormData con el fichero.
        body: {
          file: input.file.name,
          accountId: input.accountId,
          fromDate: input.fromDate || undefined,
          toDate: input.toDate || undefined,
        },
        bodySerializer: () => {
          const form = new FormData()
          form.append('file', input.file)
          if (input.accountId !== undefined) {
            form.append('accountId', String(input.accountId))
          }
          if (input.fromDate) {
            form.append('fromDate', input.fromDate)
          }
          if (input.toDate) {
            form.append('toDate', input.toDate)
          }
          return form
        },
      })

      return readData<BankStatementImport>(response, data, error)
    },
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: bankingQueryKeys.imports() }),
        queryClient.invalidateQueries({ queryKey: bankingQueryKeys.accounts() }),
        queryClient.invalidateQueries({ queryKey: ['banking', 'movements'] }),
        queryClient.invalidateQueries({ queryKey: ['banking', 'reconcile'] }),
      ])
    },
  })
}

export function useBankMovements(params: MovementQueryParams) {
  return useQuery({
    queryKey: bankingQueryKeys.movements(params),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/bank-movements', {
        params: {
          query: {
            accountId: params.accountId,
            kind: params.kind,
            status: params.status,
            q: params.search.trim() || undefined,
            from: params.from || undefined,
            to: params.to || undefined,
            page: params.page,
          },
        },
      })

      return readData<BankMovementList>(response, data, error)
    },
  })
}

export function useReconciliation(params: ReconcileQueryParams) {
  return useQuery({
    queryKey: bankingQueryKeys.reconcile(params),
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/reconciliation', {
        params: {
          query: {
            accountId: params.accountId,
            page: params.page,
          },
        },
      })

      return readData<ReconcileList>(response, data, error)
    },
  })
}

export function useSearchReconcileMembers(
  transactionId: number,
  query: string,
  accountId: number | undefined,
  page: number,
  enabled: boolean,
) {
  return useQuery({
    queryKey: bankingQueryKeys.memberSearch(transactionId, query, accountId, page),
    queryFn: async () => {
      const { data, error, response } = await api.GET(
        '/api/v1/reconciliation/{transactionId}/members',
        {
          params: {
            path: { transactionId },
            query: {
              q: query.trim() || undefined,
              accountId,
              page,
            },
          },
        },
      )

      return readData<ReconcileMemberSearch>(response, data, error)
    },
    enabled: enabled && Number.isInteger(transactionId) && transactionId > 0,
  })
}

export type ConfirmReconciliationInput = ReconcileConfirmRequest & {
  transactionId: number
}

export function useConfirmReconciliation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async ({ transactionId, ...body }: ConfirmReconciliationInput) => {
      const { data, error, response } = await api.POST(
        '/api/v1/reconciliation/{transactionId}/confirm',
        {
          params: { path: { transactionId } },
          body,
        },
      )

      return readData<ReconcileDone>(response, data, error)
    },
    onSuccess: async () => {
      // La fila ya tiene su estado final; solo se refresca la tabla de
      // movimientos para cuando se vuelva a ella.
      await queryClient.invalidateQueries({ queryKey: ['banking', 'movements'] })
    },
  })
}

export function useMarkNotAFee() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (transactionId: number) => {
      const { data, error, response } = await api.POST(
        '/api/v1/reconciliation/{transactionId}/not-a-fee',
        { params: { path: { transactionId } } },
      )

      return readData<ReconcileDone>(response, data, error)
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['banking', 'movements'] })
    },
  })
}

export function useIgnoreReconciliation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (transactionId: number) => {
      const { data, error, response } = await api.POST(
        '/api/v1/reconciliation/{transactionId}/ignore',
        { params: { path: { transactionId } } },
      )

      return readData<ReconcileDone>(response, data, error)
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['banking', 'movements'] })
    },
  })
}

export function useUndoReconciliation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (transactionId: number) => {
      const { data, error, response } = await api.POST(
        '/api/v1/reconciliation/{transactionId}/undo',
        { params: { path: { transactionId } } },
      )

      return readData<ReconcileDone>(response, data, error)
    },
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['banking', 'reconcile'] }),
        queryClient.invalidateQueries({ queryKey: ['banking', 'movements'] }),
      ])
    },
  })
}

export function useConfirmAllReconciliation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (accountId: number) => {
      const { data, error, response } = await api.POST('/api/v1/reconciliation/confirm-all', {
        body: { accountId },
      })

      return readData<ReconcileBulkConfirm>(response, data, error)
    },
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['banking', 'reconcile'] }),
        queryClient.invalidateQueries({ queryKey: ['banking', 'movements'] }),
      ])
    },
  })
}

/** Los dos nombres que usa la pantalla de cuentas. */
export type BankAccountOption = Pick<BankAccountSummary, 'id' | 'displayName' | 'maskedIban'>
