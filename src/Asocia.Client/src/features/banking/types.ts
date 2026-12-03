import type { Role } from '@/api/me'
import type { components } from '@/api/schema'
import { PERMISSION_ROLES } from '@/app/permissions'

// Alias cortos de los DTOs de la API de banco. El nombre del contrato
// (components['schemas'][...]) sigue siendo el del DTO de .NET.
export type BankAccountSummary = components['schemas']['BankAccountSummaryResponse']
export type BankAccountList = components['schemas']['BankAccountListResponse']
export type BankAccountDetails = components['schemas']['BankAccountDetailsResponse']
export type BankAccountRenameRequest = components['schemas']['BankAccountRenameRequest']

export type BankStatementImportList = components['schemas']['BankStatementImportListResponse']
export type BankStatementImportRow = components['schemas']['BankStatementImportRowResponse']
export type BankStatementImport = components['schemas']['BankStatementImportResponse']

export type BankMovementKind = components['schemas']['BankMovementKind']
export type BankTransactionStatus = NonNullable<components['schemas']['BankTransactionStatus']>
export type BankMovement = components['schemas']['BankMovementResponse']
export type BankMovementList = components['schemas']['BankMovementListResponse']

export type ReconcileList = components['schemas']['ReconcileListResponse']
export type ReconcileRow = components['schemas']['ReconcileRowResponse']
export type ReconcileSuggestion = components['schemas']['ReconcileSuggestionResponse']
export type ReconcileMonthChoice = components['schemas']['ReconcileMonthChoiceResponse']
export type ReconcileDebtOption = components['schemas']['ReconcileDebtOptionResponse']
export type ReconcileMemberOption = components['schemas']['ReconcileMemberOptionResponse']
export type ReconcileMemberSearch = components['schemas']['ReconcileMemberSearchResponse']
export type ReconcileDone = components['schemas']['ReconcileDoneResponse']
export type ReconcileConfirmRequest = components['schemas']['ReconcileConfirmRequest']
export type ReconcileBulkConfirm = components['schemas']['ReconcileBulkConfirmResponse']

// @deprecated Usa la política `treasury` de `app/permissions.ts` (`useCan()`).
export const TREASURY_ROLES: Role[] = [...PERMISSION_ROLES.treasury]

export const MOVEMENT_KINDS: BankMovementKind[] = ['All', 'Income', 'Expense']

export const MOVEMENT_STATUSES: BankTransactionStatus[] = [
  'Unreviewed',
  'Matched',
  'Categorized',
  'NotAFee',
  'Ignored',
]

export type MovementFilters = {
  accountId?: number
  kind: BankMovementKind
  status?: BankTransactionStatus
  search: string
  from: string
  to: string
  page: number
}
