import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'

import type { Role } from '@/api/me'
import { FeeChargesPage } from '@/features/fees/admin/FeeChargesPage'
import { inventedCharge, installFeesApi } from '@/features/fees/admin/testUtils'
import { inventedMe, jsonResponse, problemResponse } from '@/test/fetch'
import { renderWithProviders } from '@/test/render'

const ensureDuePath = '/api/v1/fee-charges/ensure-due'
const chargesPath = '/api/v1/fee-charges'
const mePath = '/api/v1/me'

type PageAnswer = {
  roles?: Role[]
  created?: number
  ensureFails?: boolean
  /** Deja que la lista termine de cargar antes de contestar ensure-due. */
  delayEnsure?: boolean
}

function mockPage(answer: PageAnswer = {}) {
  const { requests } = installFeesApi(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === mePath) {
      return jsonResponse({ ...inventedMe, roles: answer.roles ?? ['Treasurer'] })
    }

    if (url.pathname === ensureDuePath && request.method === 'POST') {
      if (answer.delayEnsure) {
        await new Promise((resolve) => setTimeout(resolve, 10))
      }

      return answer.ensureFails
        ? problemResponse(500, 'internal.error')
        : jsonResponse({ created: answer.created ?? 0 })
    }

    if (url.pathname === chargesPath && request.method === 'GET') {
      return jsonResponse({
        status: 'open',
        feeTypes: [],
        rows: [inventedCharge()],
        totals: { count: 1, amount: 15, paid: 4.5, pending: 10.5 },
      })
    }

    return problemResponse(404, 'not_found')
  })

  const of = (path: string, method: string) =>
    requests.filter((request) => request.path === path && request.method === method)

  return {
    requests,
    ensureDue: () => of(ensureDuePath, 'POST'),
    list: () => of(chargesPath, 'GET'),
    me: () => of(mePath, 'GET'),
  }
}

describe('useEnsureDueCharges', () => {
  it('pide las cuotas que falten una sola vez, también con StrictMode', async () => {
    const mock = mockPage()

    await renderWithProviders(<FeeChargesPage />, {
      route: '/fees/charges',
      strict: true,
    })

    await screen.findByRole('table')
    await waitFor(() => expect(mock.ensureDue()).toHaveLength(1))
    expect(mock.ensureDue()).toHaveLength(1)
  })

  it('vuelve a pedir la lista cuando ha creado cuotas', async () => {
    const mock = mockPage({ created: 2, delayEnsure: true })

    await renderWithProviders(<FeeChargesPage />, { route: '/fees/charges' })

    await screen.findByRole('table')
    await waitFor(() => expect(mock.list().length).toBeGreaterThanOrEqual(2))
    expect(screen.getByText('Marta Puig (11)')).toBeInTheDocument()
  })

  it('pinta la lista igual si ensure-due falla', async () => {
    const mock = mockPage({ ensureFails: true })

    await renderWithProviders(<FeeChargesPage />, { route: '/fees/charges' })

    expect(await screen.findByRole('table')).toBeInTheDocument()
    expect(screen.getByText('Marta Puig (11)')).toBeInTheDocument()

    await waitFor(() => expect(mock.ensureDue()).toHaveLength(1))
    expect(mock.list()).toHaveLength(1)
  })

  it('no pide nada sin un rol de Tesorería', async () => {
    const mock = mockPage({ roles: ['Secretary'] })

    await renderWithProviders(<FeeChargesPage />, { route: '/fees/charges' })

    await screen.findByRole('table')
    await waitFor(() => expect(mock.me()).toHaveLength(1))
    expect(mock.ensureDue()).toHaveLength(0)
  })
})
