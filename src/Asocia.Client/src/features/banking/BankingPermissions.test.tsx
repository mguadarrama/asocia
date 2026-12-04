import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'

import { i18n } from '@/i18n'
import { AccountsPage } from '@/features/banking/AccountsPage'
import { MovementsPage } from '@/features/banking/MovementsPage'
import {
  inventedAccounts,
  inventedMovementList,
  withCsrf,
} from '@/features/banking/testFixtures'
import { renderWithProviders } from '@/test/render'
import { installFetch, jsonResponse, problemResponse } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'banking', ...options })
}

function mockBanking() {
  return installFetch(
    withCsrf(async (request) => {
      const url = new URL(request.url)

      if (url.pathname === '/api/v1/bank-movements' && request.method === 'GET') {
        return jsonResponse(inventedMovementList)
      }

      if (url.pathname === '/api/v1/bank-accounts' && request.method === 'GET') {
        return jsonResponse(inventedAccounts)
      }

      return problemResponse(404, 'not_found')
    }, ['President']),
  )
}

describe('Banco en modo consulta (Presidente)', () => {
  it('movimientos no ofrece importar ni operar, y revisar ingresos solo desde la navegación', async () => {
    mockBanking()

    await renderWithProviders(<MovementsPage />, { route: '/banking' })

    await screen.findByRole('table')

    expect(screen.queryByRole('link', { name: t('Link_Import') })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: t('Action_Review') })).not.toBeInTheDocument()

    // Revisar ingresos se consulta (navegación) pero no se opera: el único
    // enlace es el de la subnavegación, no el botón de la pantalla (tarea 253).
    expect(screen.getAllByRole('link', { name: t('Reconcile_Title') })).toHaveLength(1)

    const nav = screen.getByRole('navigation', { name: t('Banking_Nav') })
    expect(nav).not.toHaveTextContent(t('Link_Import'))
    expect(nav).toHaveTextContent(t('Reconcile_Title'))
  })

  it('las cuentas no ofrecen renombrar', async () => {
    mockBanking()

    await renderWithProviders(<AccountsPage />, { route: '/banking/accounts' })

    await screen.findByRole('heading', { name: t('Accounts_Title') })
    expect((await screen.findAllByText('Cuenta de la asociación')).length).toBeGreaterThan(0)
    expect(screen.queryByRole('button', { name: t('Action_Rename') })).not.toBeInTheDocument()
  })
})
