import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { CashPage } from '@/features/ledger/CashPage'
import {
  inventedCashEntry,
  inventedCashEntryEdit,
  inventedCashPage,
  inventedFeeMemberSearch,
  mockLedgerApi,
} from '@/features/ledger/testFixtures'
import { renderWithProviders } from '@/test/render'
import { emptyResponse, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'ledger', ...options })
}

function mockCashApi(options?: { page?: typeof inventedCashPage; error?: boolean }) {
  return mockLedgerApi(async (request) => {
    const url = new URL(request.url)
    const path = url.pathname
    const method = request.method

    if (path === '/api/v1/cash-entries' && method === 'GET') {
      if (options?.error) {
        return problemResponse(500, 'internal.error')
      }

      return jsonResponse(options?.page ?? inventedCashPage)
    }

    if (path === '/api/v1/cash-entries' && method === 'POST') {
      return jsonResponse(inventedCashEntry, 201)
    }

    if (path === '/api/v1/cash-entries/202' && method === 'GET') {
      return jsonResponse(inventedCashEntryEdit)
    }

    if (path === '/api/v1/cash-entries/202' && method === 'DELETE') {
      return emptyResponse(204)
    }

    if (path === '/api/v1/cash-entries/202' && method === 'PUT') {
      return jsonResponse(inventedCashEntry)
    }

    if (path === '/api/v1/cash-entries/fee-members') {
      return jsonResponse(inventedFeeMemberSearch)
    }

    if (path === '/api/v1/cash-entries/fee-payments') {
      return jsonResponse({ entries: [] })
    }

    return problemResponse(404, 'not_found')
  })
}

describe('CashPage', () => {
  it('pinta los apuntes, el saldo y los totales', async () => {
    mockCashApi()

    await renderWithProviders(<CashPage />, { route: '/ledger/cash' })

    expect((await screen.findAllByText('Bombillas del local')).length).toBeGreaterThan(0)
    expect((screen.getAllByText('Júlia Ferrer Casals')).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Cash_CurrentBalance'))).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Cash_Totals_Incomes'))).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Cash_Totals_Expenses'))).length).toBeGreaterThan(0)
  })

  it('muestra el estado vacío', async () => {
    mockCashApi({ page: { ...inventedCashPage, rows: [] } })

    await renderWithProviders(<CashPage />, { route: '/ledger/cash' })

    expect(await screen.findByText(t('Cash_Empty'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockCashApi({ error: true })

    await renderWithProviders(<CashPage />, { route: '/ledger/cash' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('añade un apunte de salida con el importe en negativo', async () => {
    const fetchMock = mockCashApi()
    const user = userEvent.setup()

    await renderWithProviders(<CashPage />, { route: '/ledger/cash' })
    await screen.findAllByText('Bombillas del local')

    await user.type(screen.getByLabelText(t('Cash_Form_Description')), 'Bombillas nuevas')
    await user.selectOptions(screen.getByLabelText(t('Cash_Form_Type')), 'out')
    await user.type(screen.getByLabelText(t('Cash_Form_Amount')), '25')
    await user.selectOptions(
      screen.getByLabelText(t('Cash_Form_Category'), { selector: '#new-entry-category' }),
      '3',
    )
    await user.click(screen.getByRole('button', { name: t('Cash_Action_Add') }))

    await waitFor(() => {
      const posts = requestsTo(fetchMock, '/api/v1/cash-entries').filter(
        (request) => request.method === 'POST',
      )
      expect(posts.length).toBe(1)
    })

    const post = requestsTo(fetchMock, '/api/v1/cash-entries').find(
      (request) => request.method === 'POST',
    )!
    expect(await post.json()).toEqual({
      cashAccountId: 1,
      date: '2026-10-15',
      description: 'Bombillas nuevas',
      amount: -25,
      categoryId: 3,
    })
  })

  it('edita un apunte y mantiene el signo del importe', async () => {
    const fetchMock = mockCashApi()
    const user = userEvent.setup()

    await renderWithProviders(<CashPage />, { route: '/ledger/cash' })
    await screen.findAllByText('Bombillas del local')

    await user.click(screen.getAllByRole('button', { name: t('Action_Edit') })[1])
    const dialog = await screen.findByRole('dialog')
    const description = await within(dialog).findByLabelText(t('Cash_Form_Description'))
    await user.clear(description)
    await user.type(description, 'Bombillas nuevas')
    await user.click(within(dialog).getByRole('button', { name: t('Action_Save') }))

    await waitFor(() => {
      const puts = requestsTo(fetchMock, '/api/v1/cash-entries/202').filter(
        (request) => request.method === 'PUT',
      )
      expect(puts.length).toBe(1)
    })

    const put = requestsTo(fetchMock, '/api/v1/cash-entries/202').find(
      (request) => request.method === 'PUT',
    )!
    expect(await put.json()).toEqual({
      date: '2026-10-03',
      description: 'Bombillas nuevas',
      amount: -25,
      categoryId: 3,
    })
  })

  it('borra un apunte después de confirmarlo', async () => {    const fetchMock = mockCashApi()
    const user = userEvent.setup()

    await renderWithProviders(<CashPage />, { route: '/ledger/cash' })
    await screen.findAllByText('Bombillas del local')

    await user.click(screen.getAllByRole('button', { name: t('Action_Delete') })[0])
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText(t('Confirm_Delete'))).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: t('Action_Delete') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/cash-entries/201')[0]?.method).toBe('DELETE')
    })
  })

  it('cobra una cuota en efectivo con el socio elegido', async () => {
    const fetchMock = mockCashApi()
    const user = userEvent.setup()

    await renderWithProviders(<CashPage />, { route: '/ledger/cash' })
    await screen.findAllByText('Bombillas del local')

    await user.click(screen.getByRole('button', { name: t('Cash_Action_RecordFee') }))
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByLabelText(t('Cash_Fee_Search')), 'Júlia')
    await user.click(within(dialog).getByRole('button', { name: t('Cash_Fee_Search') }))
    expect(await within(dialog).findByText(/Júlia Ferrer Casals/)).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: t('Cash_Fee_Record') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/cash-entries/fee-payments').length).toBe(1)
    })

    const post = requestsTo(fetchMock, '/api/v1/cash-entries/fee-payments')[0]
    expect(await post.json()).toEqual({
      memberId: 7,
      month: '2026-10-01',
      amount: 12.5,
      date: '2026-10-15',
      cashAccountId: 1,
    })
  })

  it('pinta la descripción del apunte como texto, sin interpretar HTML', async () => {
    const row = inventedCashPage.rows[1]
    const description = "<script>alert('caja')</script> & socios"
    mockCashApi({
      page: {
        ...inventedCashPage,
        rows: [{ ...row, entry: { ...row.entry, description } }],
      },
    })

    const { container } = await renderWithProviders(<CashPage />, { route: '/ledger/cash' })

    expect((await screen.findAllByText(description)).length).toBeGreaterThan(0)
    expect(container.querySelector('script')).toBeNull()
    expect(container.querySelector('img')).toBeNull()
  })
})
