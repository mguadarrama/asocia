import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { CashAccountsPage } from '@/features/ledger/CashAccountsPage'
import { inventedCashAccounts, mockLedgerApi } from '@/features/ledger/testFixtures'
import { renderWithProviders } from '@/test/render'
import { emptyResponse, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'ledger', ...options })
}

function mockAccountsApi(options?: { list?: typeof inventedCashAccounts; error?: boolean }) {
  return mockLedgerApi(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/cash-accounts' && request.method === 'GET') {
      if (options?.error) {
        return problemResponse(500, 'internal.error')
      }

      return jsonResponse(options?.list ?? inventedCashAccounts)
    }

    if (path === '/api/v1/cash-accounts' && request.method === 'POST') {
      return jsonResponse(
        {
          id: 9,
          name: 'Caja nueva',
          openingBalance: 50.25,
          openingDate: '2026-01-01',
          isActive: true,
        },
        201,
      )
    }

    if (path === '/api/v1/cash-accounts/2/toggle-active') {
      return emptyResponse(204)
    }

    if (path === '/api/v1/cash-accounts/1' && request.method === 'PUT') {
      return jsonResponse({
        id: 1,
        name: 'Caja renombrada',
        openingBalance: 100,
        openingDate: '2026-01-01',
        isActive: true,
      })
    }

    return problemResponse(404, 'not_found')
  })
}

describe('CashAccountsPage', () => {
  it('pinta las cajas con su saldo y su estado', async () => {
    mockAccountsApi()

    await renderWithProviders(<CashAccountsPage />, { route: '/ledger/accounts' })

    expect((await screen.findAllByText('Caja del local')).length).toBeGreaterThan(0)
    expect((screen.getAllByText('Caja de actividades')).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Status_Active'))).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Status_Inactive'))).length).toBeGreaterThan(0)
  })

  it('muestra el estado vacío', async () => {
    mockAccountsApi({ list: { items: [] } })

    await renderWithProviders(<CashAccountsPage />, { route: '/ledger/accounts' })

    expect(await screen.findByText(t('CashAccounts_Empty'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockAccountsApi({ error: true })

    await renderWithProviders(<CashAccountsPage />, { route: '/ledger/accounts' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('crea una caja con el saldo inicial en coma decimal', async () => {
    const fetchMock = mockAccountsApi()
    const user = userEvent.setup()

    await renderWithProviders(<CashAccountsPage />, { route: '/ledger/accounts' })
    await screen.findAllByText('Caja del local')

    await user.click(screen.getByRole('button', { name: t('CashAccounts_Create_Title') }))
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByLabelText(t('CashAccounts_Form_Name')), 'Caja nueva')
    await user.type(
      within(dialog).getByLabelText(t('CashAccounts_Form_OpeningBalance')),
      '50,25',
    )
    await user.type(
      within(dialog).getByLabelText(t('CashAccounts_Form_OpeningDate')),
      '2026-01-01',
    )
    await user.click(within(dialog).getByRole('button', { name: t('Action_Save') }))

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/cash-accounts').filter(
          (request) => request.method === 'POST',
        ).length,
      ).toBe(1)
    })

    const post = requestsTo(fetchMock, '/api/v1/cash-accounts').find(
      (request) => request.method === 'POST',
    )!
    expect(await post.json()).toEqual({
      name: 'Caja nueva',
      openingBalance: 50.25,
      openingDate: '2026-01-01',
      isActive: true,
    })
  })

  it('edita una caja con su saldo inicial', async () => {
    const fetchMock = mockAccountsApi()
    const user = userEvent.setup()

    await renderWithProviders(<CashAccountsPage />, { route: '/ledger/accounts' })
    await screen.findAllByText('Caja del local')

    await user.click(screen.getAllByRole('button', { name: t('Action_Edit') })[0])
    const dialog = await screen.findByRole('dialog')
    const name = within(dialog).getByLabelText(t('CashAccounts_Form_Name'))
    await user.clear(name)
    await user.type(name, 'Caja renombrada')
    await user.click(within(dialog).getByRole('button', { name: t('Action_Save') }))

    await waitFor(() => {
      const puts = requestsTo(fetchMock, '/api/v1/cash-accounts/1').filter(
        (request) => request.method === 'PUT',
      )
      expect(puts.length).toBe(1)
    })

    const put = requestsTo(fetchMock, '/api/v1/cash-accounts/1').find(
      (request) => request.method === 'PUT',
    )!
    expect(await put.json()).toEqual({
      name: 'Caja renombrada',
      openingBalance: 100,
      openingDate: '2026-01-01',
      isActive: true,
    })
  })

  it('activa o desactiva una caja sin borrarla', async () => {
    const fetchMock = mockAccountsApi()
    const user = userEvent.setup()

    await renderWithProviders(<CashAccountsPage />, { route: '/ledger/accounts' })
    await screen.findAllByText('Caja de actividades')

    await user.click(screen.getAllByRole('button', { name: t('Action_Activate') })[0])

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/cash-accounts/2/toggle-active').length).toBe(1)
    })
  })
})
