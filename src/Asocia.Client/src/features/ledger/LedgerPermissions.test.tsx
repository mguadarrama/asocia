import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'

import { i18n } from '@/i18n'
import { CashAccountsPage } from '@/features/ledger/CashAccountsPage'
import { CashPage } from '@/features/ledger/CashPage'
import { CategoriesPage } from '@/features/ledger/CategoriesPage'
import { ClassifyPage } from '@/features/ledger/ClassifyPage'
import { LedgerMovementsPage } from '@/features/ledger/LedgerMovementsPage'
import { RulesPage } from '@/features/ledger/RulesPage'
import {
  inventedCashAccounts,
  inventedCashPage,
  inventedCategories,
  inventedCategoryList,
  inventedClassification,
  inventedMovements,
  inventedRules,
  mockLedgerApi,
} from '@/features/ledger/testFixtures'
import { renderWithProviders } from '@/test/render'
import { jsonResponse, problemResponse } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'ledger', ...options })
}

function mockReadOnly() {
  return mockLedgerApi(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === '/api/v1/cash-entries' && request.method === 'GET') {
      return jsonResponse(inventedCashPage)
    }
    if (url.pathname === '/api/v1/cash-accounts' && request.method === 'GET') {
      return jsonResponse(inventedCashAccounts)
    }
    if (url.pathname === '/api/v1/ledger-categories' && request.method === 'GET') {
      return jsonResponse(inventedCategoryList)
    }
    if (url.pathname === '/api/v1/category-rules' && request.method === 'GET') {
      return jsonResponse(inventedRules)
    }
    if (url.pathname === '/api/v1/ledger-movements/pending' && request.method === 'GET') {
      return jsonResponse(inventedClassification)
    }
    if (url.pathname === '/api/v1/ledger-movements' && request.method === 'GET') {
      return jsonResponse(inventedMovements)
    }

    return problemResponse(404, 'not_found')
  }, ['President'])
}

describe('Contabilidad en modo consulta (Presidente)', () => {
  it('la caja no ofrece añadir apuntes, cobrar cuotas ni editar', async () => {
    mockReadOnly()

    await renderWithProviders(<CashPage />, { route: '/ledger/cash' })

    await screen.findAllByText(inventedCashPage.rows[0].entry.description)

    expect(screen.queryByRole('button', { name: t('Cash_Action_Add') })).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: t('Cash_Action_RecordFee') }),
    ).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Edit') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Delete') })).not.toBeInTheDocument()
  })

  it('las cajas no ofrecen crear, editar ni activar', async () => {
    mockReadOnly()

    await renderWithProviders(<CashAccountsPage />, { route: '/ledger/accounts' })

    await screen.findAllByText(inventedCashAccounts.items[0].name)

    expect(
      screen.queryByRole('button', { name: t('CashAccounts_Create_Title') }),
    ).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Edit') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Deactivate') })).not.toBeInTheDocument()
  })

  it('las categorías no ofrecen crear, editar ni activar', async () => {
    mockReadOnly()

    await renderWithProviders(<CategoriesPage />, { route: '/ledger/categories' })

    await screen.findAllByText(inventedCategories[0].name)

    expect(screen.queryByRole('button', { name: t('Action_Create') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Edit') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Deactivate') })).not.toBeInTheDocument()
  })

  it('las reglas no ofrecen guardar ni borrar', async () => {
    mockReadOnly()

    await renderWithProviders(<RulesPage />, { route: '/ledger/rules' })

    await screen.findAllByText(inventedRules.items[0].movementKey)

    expect(screen.queryByRole('button', { name: t('Action_Save') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Delete') })).not.toBeInTheDocument()
  })

  it('clasificar no ofrece clasificar ni aplicar sugerencias', async () => {
    mockReadOnly()

    await renderWithProviders(<ClassifyPage />, { route: '/ledger/classify' })

    await screen.findAllByText(inventedClassification.cards[0].transaction.movement)

    expect(screen.queryByRole('button', { name: t('Action_Classify') })).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: t('Classify_ApplyAll', { p0: 2 }) }),
    ).not.toBeInTheDocument()
  })

  it('los movimientos no ofrecen cambiar ni quitar la categoría', async () => {
    mockReadOnly()

    await renderWithProviders(<LedgerMovementsPage />, { route: '/ledger/movements' })

    await screen.findAllByText(inventedMovements.rows[0].transaction.movement)

    expect(
      screen.queryByRole('button', { name: t('Action_ChangeCategory') }),
    ).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Remove') })).not.toBeInTheDocument()
  })
})

