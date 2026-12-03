import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'
import { Route, Routes } from 'react-router'

import { i18n } from '@/i18n'
import { AccountPage } from '@/features/banking/AccountPage'
import { inventedAccountDetails, withCsrf } from '@/features/banking/testFixtures'
import type { BankAccountDetails } from '@/features/banking/types'
import { renderWithProviders } from '@/test/render'
import { installFetch, jsonResponse, problemResponse } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'banking', ...options })
}

function accountRoute() {
  return (
    <Routes>
      <Route path="/banking/accounts/:id" element={<AccountPage />} />
    </Routes>
  )
}

function mockAccountApi(options?: { details?: BankAccountDetails; error?: boolean }) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname
      if (path === '/api/v1/bank-accounts/1') {
        if (options?.error) {
          return problemResponse(404, 'banking.account_not_found')
        }

        return jsonResponse(options?.details ?? inventedAccountDetails)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

describe('AccountPage', () => {
  it('pinta la ficha con el IBAN completo', async () => {
    mockAccountApi()

    await renderWithProviders(accountRoute(), { route: '/banking/accounts/1' })

    expect(
      await screen.findByText(t('Account_Title', { p0: 'Cuenta de la asociación' })),
    ).toBeInTheDocument()
    expect(screen.getByText('ES0000000000000000000001')).toBeInTheDocument()
    expect(screen.getByText('CaixaBankXls')).toBeInTheDocument()
  })

  it('traduce el error de cuenta no encontrada', async () => {
    mockAccountApi({ error: true })

    await renderWithProviders(accountRoute(), { route: '/banking/accounts/1' })

    expect(
      await screen.findByText(i18n.t('errors.banking.account_not_found', { ns: 'common' })),
    ).toBeInTheDocument()
  })
})
