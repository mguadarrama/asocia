import type { Me, Role } from '@/api/me'
import { inventedMe, jsonResponse, installFetch, type FetchHandler } from '@/test/fetch'

import type {
  AccountStatement,
  CashAccountList,
  CashBookPage,
  CashEntry,
  CashEntryEdit,
  CashFeeMemberSearch,
  CategoryRuleList,
  ClassificationQueue,
  ClassifiedMovements,
  LedgerCategory,
  LedgerCategoryList,
} from './types'

export const TREASURY: Role[] = ['Treasurer']

export function meWithRoles(roles: Role[]): Me {
  return { ...inventedMe, displayName: 'Marta Puig', roles }
}

/** Envuelve un manejador para no repetir el CSRF en cada test. */
export function withCsrf(handler: FetchHandler): FetchHandler {
  return (request) => {
    const path = new URL(request.url).pathname
    if (path === '/api/v1/auth/csrf') {
      return new Response(JSON.stringify({ token: 'invented-csrf' }), {
        status: 200,
        headers: { 'content-type': 'application/json' },
      })
    }

    return handler(request)
  }
}

/** Simula la API de contabilidad: CSRF, la sesión y el manejador del test. */
export function mockLedgerApi(handler: FetchHandler, roles: Role[] = TREASURY) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname
      if (path === '/api/v1/me') {
        return jsonResponse(meWithRoles(roles))
      }

      return handler(request)
    }),
  )
}

export const inventedCategories: LedgerCategory[] = [
  { id: 1, name: 'Cuotas', kind: 'Income', sortOrder: 1, isActive: true },
  { id: 3, name: 'Mantenimiento', kind: 'Expense', sortOrder: 2, isActive: true },
  { id: 4, name: 'Traspaso', kind: 'Transfer', sortOrder: 3, isActive: false },
]

export const inventedCategoryList: LedgerCategoryList = { items: inventedCategories }

export const inventedCashAccounts: CashAccountList = {
  items: [
    {
      id: 1,
      name: 'Caja del local',
      openingBalance: 100,
      openingDate: '2026-01-01',
      isActive: true,
      balance: 87.5,
    },
    {
      id: 2,
      name: 'Caja de actividades',
      openingBalance: 0,
      openingDate: '2026-06-01',
      isActive: false,
      balance: 0,
    },
  ],
}

export const inventedCashPage: CashBookPage = {
  today: '2026-10-15',
  accounts: [
    { id: 1, name: 'Caja del local', isActive: true, openingBalance: 100 },
    { id: 2, name: 'Caja de actividades', isActive: false, openingBalance: 0 },
  ],
  accountId: 1,
  categories: inventedCategories,
  months: ['2026-10-01', '2026-09-01'],
  rows: [
    {
      entry: {
        id: 201,
        cashAccountId: 1,
        date: '2026-10-02',
        description: 'Cuota 2026-10',
        amount: 12.5,
        categoryId: null,
        isFeePayment: true,
      },
      balanceAfter: 112.5,
      category: null,
      memberName: 'Júlia Ferrer Casals',
      supportingDocumentCount: 1,
    },
    {
      entry: {
        id: 202,
        cashAccountId: 1,
        date: '2026-10-03',
        description: 'Bombillas del local',
        amount: -25,
        categoryId: 3,
        isFeePayment: false,
      },
      balanceAfter: 87.5,
      category: inventedCategories[1],
      memberName: null,
      supportingDocumentCount: 0,
    },
  ],
  currentBalance: 87.5,
  totalIncomes: 12.5,
  totalExpenses: 25,
  totalNet: -12.5,
}

export const inventedCashEntry: CashEntry = {
  id: 202,
  cashAccountId: 1,
  date: '2026-10-03',
  description: 'Bombillas del local',
  amount: -25,
  categoryId: 3,
  isFeePayment: false,
}

export const inventedCashEntryEdit: CashEntryEdit = {
  entry: inventedCashEntry,
  categories: inventedCategories,
}

export const inventedFeeMemberSearch: CashFeeMemberSearch = {
  items: [
    {
      memberId: 7,
      name: 'Júlia Ferrer Casals',
      alias: 'Júlia F.',
      number: 12,
      hasMonthlyFee: true,
      months: [
        {
          periodStart: '2026-09-01',
          amount: 12.5,
          pending: 12.5,
          paid: false,
          suggested: false,
        },
        {
          periodStart: '2026-10-01',
          amount: 12.5,
          pending: 12.5,
          paid: false,
          suggested: true,
        },
      ],
    },
  ],
}

export const inventedRules: CategoryRuleList = {
  items: [
    {
      id: 31,
      movementKey: 'REBUT DOMICILIAT',
      detailsKey: 'ENDESA',
      categoryId: 3,
      category: inventedCategories[1],
      categories: inventedCategories,
    },
    {
      id: 32,
      movementKey: 'TRASPAS',
      detailsKey: null,
      categoryId: 4,
      category: inventedCategories[2],
      categories: inventedCategories,
    },
  ],
}

export const inventedClassification: ClassificationQueue = {
  accounts: [
    { id: 1, displayName: 'Cuenta de la asociación' },
    { id: 2, displayName: 'Cuenta de actividades' },
  ],
  accountId: 1,
  kind: 'All',
  pageNumber: 1,
  pageCount: 2,
  pageSize: 25,
  totalPending: 3,
  suggestedCount: 2,
  cards: [
    {
      transaction: {
        id: 501,
        bookingDate: '2026-10-03',
        movement: 'REBUT DOMICILIAT',
        details: 'ENDESA',
        amount: -45.2,
        categoryId: null,
      },
      suggested: inventedCategories[1],
      categories: inventedCategories,
    },
  ],
}

export const inventedMovements: ClassifiedMovements = {
  years: [2026, 2025],
  year: 2026,
  categoryId: null,
  categories: inventedCategories,
  rows: [
    {
      transaction: {
        id: 502,
        bookingDate: '2026-10-04',
        movement: 'REBUT DOMICILIAT',
        details: 'ENDESA',
        amount: -45.2,
        categoryId: 3,
      },
      category: inventedCategories[1],
      options: inventedCategories,
    },
  ],
  totals: [{ categoryName: 'Mantenimiento', expenses: 45.2, incomes: 0, balance: -45.2 }],
  totalExpenses: 45.2,
  totalIncomes: 0,
  totalBalance: -45.2,
}

export const inventedStatement: AccountStatement = {
  from: '2026-01-01',
  to: '2026-10-15',
  bankBalances: [{ name: 'Cuenta de la asociación', opening: 1000, closing: 1200 }],
  cashBalances: [{ name: 'Caja del local', opening: 100, closing: 87.5 }],
  openingBank: 1000,
  closingBank: 1200,
  openingCash: 100,
  closingCash: 87.5,
  openingTotal: 1100,
  closingTotal: 1287.5,
  months: [
    {
      month: '2026-09-01',
      bankIncomes: 100,
      bankExpenses: 20,
      bankTransfers: 0,
      bankClosing: 1080,
      cashIncomes: 12.5,
      cashExpenses: 25,
      cashTransfers: 0,
      cashClosing: 87.5,
      incomes: 112.5,
      expenses: 45,
      transfers: 0,
      closing: 1167.5,
    },
    {
      month: '2026-10-01',
      bankIncomes: 150,
      bankExpenses: 30,
      bankTransfers: 0,
      bankClosing: 1200,
      cashIncomes: 12.5,
      cashExpenses: 25,
      cashTransfers: 0,
      cashClosing: 87.5,
      incomes: 162.5,
      expenses: 55,
      transfers: 0,
      closing: 1287.5,
    },
  ],
  incomeTotals: [
    { kind: 'MemberFees', name: null, amount: 250 },
    { kind: 'Category', name: 'Subvenciones', amount: 100 },
  ],
  expenseTotals: [
    { kind: 'Category', name: 'Mantenimiento', amount: 75 },
    { kind: 'Unclassified', name: null, amount: 25 },
  ],
  transfers: 0,
  details: [
    {
      month: '2026-10-01',
      bankMovements: [
        {
          date: '2026-10-02',
          movement: 'TRANSF AL SEU FAVOR',
          details: 'JÚLIA FERRER - QUOTA',
          amount: 12.5,
          memberAlias: 'Júlia F.',
          memberFullName: 'Júlia Ferrer Casals',
          concepts: ['2026-10'],
          categoryName: null,
        },
      ],
      cashMovements: [
        {
          date: '2026-10-03',
          description: 'Bombillas del local',
          amount: -25,
          categoryName: 'Mantenimiento',
          memberName: null,
        },
      ],
    },
  ],
  warnings: [],
  totalIncomes: 275,
  totalExpenses: 100,
  totalTransfers: 0,
}
