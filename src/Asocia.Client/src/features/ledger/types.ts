import type { components } from '@/api/schema'

// Alias cortos de los DTOs de la API de contabilidad. El nombre del contrato
// (components['schemas'][...]) sigue siendo el del DTO de .NET.
export type CashAccountRow = components['schemas']['CashAccountRowResponse']
export type CashAccountList = components['schemas']['CashAccountListResponse']
export type CashAccount = components['schemas']['CashAccountResponse']
export type CashAccountRequest = components['schemas']['CashAccountRequest']
export type CashAccountOption = components['schemas']['CashAccountOptionResponse']

export type LedgerCategory = components['schemas']['LedgerCategoryResponse']
export type LedgerCategoryList = components['schemas']['LedgerCategoryListResponse']
export type LedgerCategoryKind = LedgerCategory['kind']
export type LedgerCategoryCreateRequest = components['schemas']['LedgerCategoryCreateRequest']
export type LedgerCategoryUpdateRequest = components['schemas']['LedgerCategoryUpdateRequest']

export type CashBookPage = components['schemas']['CashBookPageResponse']
export type CashEntry = components['schemas']['CashEntryResponse']
export type CashEntryRow = components['schemas']['CashEntryRowResponse']
export type CashEntryEdit = components['schemas']['CashEntryEditResponse']
export type CashEntryCreateRequest = components['schemas']['CashEntryCreateRequest']
export type CashEntryUpdateRequest = components['schemas']['CashEntryUpdateRequest']

export type CashFeeMember = components['schemas']['CashFeeMemberResponse']
export type CashFeeMemberSearch = components['schemas']['CashFeeMemberSearchResponse']
export type CashFeeMonth = components['schemas']['CashFeeMonthResponse']
export type CashFeePaymentRequest = components['schemas']['CashFeePaymentRequest']
export type CashFeePayment = components['schemas']['CashFeePaymentResponse']

export type CategoryRule = components['schemas']['CategoryRuleResponse']
export type CategoryRuleList = components['schemas']['CategoryRuleListResponse']

export type LedgerMovement = components['schemas']['LedgerMovementResponse']
export type LedgerMovementKind = components['schemas']['LedgerMovementKind']
export type LedgerAccountOption = components['schemas']['LedgerAccountOptionResponse']
export type ClassificationQueue = components['schemas']['ClassificationQueueResponse']
export type ClassificationCard = components['schemas']['ClassificationCardResponse']
export type ClassifiedMovements = components['schemas']['ClassifiedMovementsResponse']
export type ClassifiedMovementRow = components['schemas']['ClassifiedMovementRowResponse']
export type MovementCategoryTotal = components['schemas']['MovementCategoryTotalResponse']
export type RuleScope = NonNullable<components['schemas']['RuleScope']>

export type AccountStatement = components['schemas']['AccountStatementResponse']
export type MonthlyStatement = components['schemas']['MonthlyStatementResponse']
export type StatementCategoryTotal = components['schemas']['StatementCategoryTotalResponse']
export type StatementMonthDetail = components['schemas']['StatementMonthDetailResponse']
export type StatementBankMovement = components['schemas']['StatementBankMovementResponse']
export type StatementCashMovement = components['schemas']['StatementCashMovementResponse']
export type StatementWarning = components['schemas']['StatementWarningResponse']

// Justificantes (tarea 256).
export type SupportingDocument = components['schemas']['SupportingDocumentResponse']
export type SupportingDocumentList = components['schemas']['SupportingDocumentListResponse']
export type SupportingDocumentProposal =
  components['schemas']['SupportingDocumentProposalResponse']
export type SupportingDocumentProposalList =
  components['schemas']['SupportingDocumentProposalListResponse']

// La misma política que la API (Policies.Treasury) y las páginas Razor.
export { TREASURY_ROLES } from '@/features/banking/types'

export const LEDGER_KINDS: LedgerCategoryKind[] = ['Expense', 'Income', 'Transfer']

export const MOVEMENT_KINDS: LedgerMovementKind[] = ['All', 'Expense', 'Income']

export const RULE_SCOPES: RuleScope[] = ['MovementAndDetails', 'MovementOnly', 'None']
