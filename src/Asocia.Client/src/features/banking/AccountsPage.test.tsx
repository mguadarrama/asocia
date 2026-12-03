import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { AccountsPage } from '@/features/banking/AccountsPage'
import { inventedAccounts, withCsrf } from '@/features/banking/testFixtures'
import type { BankAccountList } from '@/features/banking/types'
import { renderWithProviders } from '@/test/render'
import {
  emptyResponse,
  installFetch,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'banking', ...options })
}

function mockAccountsApi(options?: { accounts?: BankAccountList; error?: boolean }) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname
      if (path === '/api/v1/bank-accounts' && request.method === 'GET') {
        if (options?.error) {
          return problemResponse(500, 'internal.error')
        }

        return jsonResponse(options?.accounts ?? inventedAccounts)
      }

      if (path === '/api/v1/bank-accounts/1' && request.method === 'PUT') {
        return emptyResponse(204)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

describe('AccountsPage', () => {
  it('pinta las cuentas con el IBAN enmascarado y su ficha', async () => {
    mockAccountsApi()

    await renderWithProviders(<AccountsPage />, { route: '/banking/accounts' })

    expect((await screen.findAllByText('Cuenta de la asociación')).length).toBeGreaterThan(0)
    expect((screen.getAllByText('ES00 **** **** **** 0001')).length).toBeGreaterThan(0)
    const table = screen.getByRole('table')
    expect(
      within(table).getAllByRole('link', { name: t('Action_View') })[0],
    ).toHaveAttribute('href', '/banking/accounts/1')
  })

  it('muestra el estado vacío', async () => {
    mockAccountsApi({ accounts: { items: [] } })

    await renderWithProviders(<AccountsPage />, { route: '/banking/accounts' })

    expect(await screen.findByText(t('Accounts_Empty'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockAccountsApi({ error: true })

    await renderWithProviders(<AccountsPage />, { route: '/banking/accounts' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('renombra una cuenta con el cuerpo correcto', async () => {
    const fetchMock = mockAccountsApi()
    const user = userEvent.setup()

    await renderWithProviders(<AccountsPage />, { route: '/banking/accounts' })

    await screen.findAllByText('Cuenta de la asociación')
    const table = screen.getByRole('table')
    await user.click(within(table).getAllByRole('button', { name: t('Action_Rename') })[0])

    const dialog = await screen.findByRole('dialog')
    const input = within(dialog).getByLabelText(t('Column_DisplayName'))
    await user.clear(input)
    await user.type(input, 'Cuenta principal')
    await user.click(within(dialog).getByRole('button', { name: t('Action_Save') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/bank-accounts/1')).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/bank-accounts/1')[0]
    expect(request.method).toBe('PUT')
    expect(await request.json()).toEqual({ displayName: 'Cuenta principal' })
    expect(await screen.findByText(t('Account_Renamed'))).toBeInTheDocument()
  })
})
