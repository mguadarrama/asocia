import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { LedgerMovementsPage } from '@/features/ledger/LedgerMovementsPage'
import { inventedMovements, mockLedgerApi } from '@/features/ledger/testFixtures'
import { renderWithProviders } from '@/test/render'
import { emptyResponse, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'ledger', ...options })
}

function mockMovementsApi(options?: { page?: typeof inventedMovements; error?: boolean }) {
  return mockLedgerApi(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/ledger-movements' && request.method === 'GET') {
      if (options?.error) {
        return problemResponse(500, 'internal.error')
      }

      return jsonResponse(options?.page ?? inventedMovements)
    }

    if (path === '/api/v1/ledger-movements/502/category') {
      return emptyResponse(204)
    }

    return problemResponse(404, 'not_found')
  })
}

describe('LedgerMovementsPage', () => {
  it('pinta los movimientos clasificados y los totales', async () => {
    mockMovementsApi()

    await renderWithProviders(<LedgerMovementsPage />, { route: '/ledger/movements' })

    expect((await screen.findAllByText('ENDESA')).length).toBeGreaterThan(0)
    expect((screen.getAllByText('Mantenimiento')).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Movements_Totals_Total'))).length).toBeGreaterThan(0)
  })

  it('muestra el estado vacío', async () => {
    mockMovementsApi({ page: { ...inventedMovements, rows: [] } })

    await renderWithProviders(<LedgerMovementsPage />, { route: '/ledger/movements' })

    expect(await screen.findByText(t('Movements_Empty'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockMovementsApi({ error: true })

    await renderWithProviders(<LedgerMovementsPage />, { route: '/ledger/movements' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('cambia la categoría de un movimiento', async () => {
    const fetchMock = mockMovementsApi()
    const user = userEvent.setup()

    await renderWithProviders(<LedgerMovementsPage />, { route: '/ledger/movements' })
    await screen.findAllByText('ENDESA')

    await user.selectOptions(screen.getAllByLabelText(t('Action_ChangeCategory'))[0], '1')
    await user.click(screen.getAllByRole('button', { name: t('Action_ChangeCategory') })[0])

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/ledger-movements/502/category').length).toBe(1)
    })

    const put = requestsTo(fetchMock, '/api/v1/ledger-movements/502/category')[0]
    expect(put.method).toBe('PUT')
    expect(await put.json()).toEqual({ categoryId: 1 })
  })

  it('quita la categoría de un movimiento', async () => {
    const fetchMock = mockMovementsApi()
    const user = userEvent.setup()

    await renderWithProviders(<LedgerMovementsPage />, { route: '/ledger/movements' })
    await screen.findAllByText('ENDESA')

    await user.click(screen.getAllByRole('button', { name: t('Action_Remove') })[0])

    await waitFor(() => {
      const requests = requestsTo(fetchMock, '/api/v1/ledger-movements/502/category')
      expect(requests.some((request) => request.method === 'DELETE')).toBe(true)
    })
  })
})
