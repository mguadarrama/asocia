import type { Me, Role } from '@/api/me'
import { inventedMe, type FetchHandler } from '@/test/fetch'

import type {
  BankAccountDetails,
  BankAccountList,
  BankAccountSummary,
  BankMovement,
  BankMovementList,
  BankStatementImport,
  BankStatementImportList,
  ReconcileBulkConfirm,
  ReconcileDone,
  ReconcileList,
  ReconcileMemberOption,
  ReconcileMemberSearch,
  ReconcileMonthChoice,
  ReconcileRow,
  ReconcileSuggestion,
} from './types'

export function meWithRoles(roles: Role[]): Me {
  return { ...inventedMe, roles }
}

export const accountOne: BankAccountSummary = {
  id: 1,
  displayName: 'Cuenta de la asociación',
  maskedIban: 'ES00 **** **** **** 0001',
}

export const accountTwo: BankAccountSummary = {
  id: 2,
  displayName: 'Cuenta de actividades',
  maskedIban: 'ES00 **** **** **** 0002',
}

export const inventedAccounts: BankAccountList = {
  items: [accountOne, accountTwo],
}

export const inventedAccountDetails: BankAccountDetails = {
  id: 1,
  displayName: 'Cuenta de la asociación',
  iban: 'ES0000000000000000000001',
  parserKey: 'CaixaBankXls',
  createdAtUtc: '2025-02-01T08:00:00Z',
}

export const incomeMovement: BankMovement = {
  id: 501,
  bookingDate: '2026-10-02',
  valueDate: '2026-10-02',
  movement: 'TRANSF AL SEU FAVOR',
  details: 'JÚLIA FERRER - QUOTA OCTUBRE',
  amount: 12.5,
  balance: 1012.5,
  status: 'Matched',
  memberId: 7,
  memberAlias: 'Júlia F.',
  memberName: 'Júlia Ferrer Casals',
  concepts: ['2026-10'],
  categoryId: null,
  categoryName: null,
  supportingDocumentCount: 0,
}

export const expenseMovement: BankMovement = {
  id: 502,
  bookingDate: '2026-10-03',
  valueDate: '2026-10-05',
  movement: 'REBUT DOMICILIAT',
  details: 'Mantenimiento del local',
  amount: -45.2,
  balance: 967.3,
  status: 'Categorized',
  memberId: null,
  memberAlias: null,
  memberName: null,
  concepts: [],
  categoryId: 3,
  categoryName: 'Mantenimiento',
  supportingDocumentCount: 2,
}

export const inventedMovementList: BankMovementList = {
  accounts: [accountOne, accountTwo],
  accountId: 1,
  kind: 'All',
  status: null,
  search: null,
  rows: [incomeMovement, expenseMovement],
  pageNumber: 1,
  pageCount: 2,
  pageSize: 100,
  totalCount: 2,
  totalIncomes: 12.5,
  totalExpenses: 45.2,
  totalBalance: -32.7,
}

export const inventedImports: BankStatementImportList = {
  items: [
    {
      importedAtUtc: '2026-10-03T09:15:00Z',
      fileName: 'extracto-octubre.xls',
      importedBy: 'Marta Puig',
      account: 'Cuenta de la asociación',
      totalRows: 30,
      newRows: 28,
      duplicateRows: 2,
      skippedBeforeDate: 1,
      skippedAfterDate: 0,
    },
  ],
}

export const inventedImportResult: BankStatementImport = {
  outcome: 'Imported',
  account: accountOne,
  importedAtUtc: '2026-10-03T09:15:00Z',
  newRows: 28,
  duplicateRows: 2,
  skippedBeforeDate: 1,
  skippedAfterDate: 0,
  firstBookingDate: '2026-10-01',
  lastBookingDate: '2026-10-31',
  balanceWarningRow: null,
}

export const monthChoices: ReconcileMonthChoice[] = [
  {
    periodStart: '2026-09-01',
    chargeId: 100,
    amount: 12.5,
    pending: 12.5,
    exists: true,
    suggested: false,
    isPaid: false,
  },
  {
    periodStart: '2026-10-01',
    chargeId: 101,
    amount: 12.5,
    pending: 12.5,
    exists: true,
    suggested: true,
    isPaid: false,
  },
]

export const suggestion: ReconcileSuggestion = {
  memberId: 7,
  memberName: 'Júlia Ferrer Casals',
  memberNumber: 12,
  memberAlias: 'Júlia F.',
  feeChargeIds: [101],
  score: 0.95,
  reasons: ['NameMatch', 'AmountMatchesCharge'],
  confidence: 'High',
  charges: [{ chargeId: 101, concept: '2026-10', pending: 12.5 }],
  hasMonthlyFee: true,
  monthChoices,
  coveredMonths: ['2026-09-01', '2026-10-01'],
  extraCharges: [],
  suggestedMonth: '2026-10-01',
}

export const reconcileRow: ReconcileRow = {
  transaction: {
    id: 501,
    bookingDate: '2026-10-02',
    movement: 'TRANSF AL SEU FAVOR',
    details: 'JÚLIA FERRER - QUOTA OCTUBRE',
    amount: 12.5,
  },
  suggestions: [suggestion],
  ambiguous: false,
}

export const noSuggestionRow: ReconcileRow = {
  transaction: {
    id: 503,
    bookingDate: '2026-10-04',
    movement: 'INGRESO EN EFECTIVO',
    details: '',
    amount: 30,
  },
  suggestions: [],
  ambiguous: false,
}

export const inventedReconcileList: ReconcileList = {
  accounts: [accountOne, accountTwo],
  accountId: 1,
  rows: [reconcileRow, noSuggestionRow],
  totalPending: 2,
  pageNumber: 1,
  pageCount: 1,
  pageSize: 25,
  confirmableCount: 1,
}

export const inventedDone: ReconcileDone = {
  transactionId: 501,
  status: 'Matched',
  memberName: 'Júlia Ferrer Casals',
  concepts: ['2026-10'],
}

export const inventedBulkConfirm: ReconcileBulkConfirm = {
  confirmed: 1,
  skipped: 0,
}

export const inventedMemberOption: ReconcileMemberOption = {
  memberId: 8,
  memberName: 'Pau Vidal Rius',
  memberNumber: 13,
  hasMonthlyFee: true,
  suggestedMonth: '2026-10-01',
  monthChoices,
  extraCharges: [],
  memberAlias: null,
}

export const inventedMemberSearch: ReconcileMemberSearch = {
  transactionId: 501,
  transactionOnPage: true,
  members: [inventedMemberOption],
}

/** Respuesta ProblemDetails con errores por campo. */
export function validationResponse(errors: Record<string, string[]>): Response {
  return new Response(JSON.stringify({ status: 400, code: 'validation.failed', errors }), {
    status: 400,
    headers: { 'content-type': 'application/problem+json' },
  })
}

/** Envuelve un manejador para no repetir el CSRF ni la sesión en cada test. */
export function withCsrf(handler: FetchHandler, roles: Role[] = ['Treasurer']): FetchHandler {
  return (request) => {
    const path = new URL(request.url).pathname
    if (path === '/api/v1/auth/csrf') {
      return new Response(JSON.stringify({ token: 'invented-csrf' }), {
        status: 200,
        headers: { 'content-type': 'application/json' },
      })
    }

    if (path === '/api/v1/me') {
      return new Response(JSON.stringify(meWithRoles(roles)), {
        status: 200,
        headers: { 'content-type': 'application/json' },
      })
    }

    return handler(request)
  }
}
