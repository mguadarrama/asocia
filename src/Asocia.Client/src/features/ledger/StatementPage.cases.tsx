import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { StatementPage } from '@/features/ledger/StatementPage'
import { inventedStatement, mockLedgerApi } from '@/features/ledger/testFixtures'
import { renderWithProviders } from '@/test/render'
import { jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'ledger', ...options })
}

const publicSettings = {
  associationName: 'Associació Inventada',
  shortName: null,
  defaultCulture: 'es' as const,
  hasLogo: false,
}

function mockStatementApi(options?: {
  statement?: typeof inventedStatement
  error?: boolean
}) {
  return mockLedgerApi(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/settings/public') {
      return jsonResponse(publicSettings)
    }

    if (path === '/api/v1/account-statement') {
      if (options?.error) {
        return problemResponse(500, 'internal.error')
      }

      return jsonResponse(options?.statement ?? inventedStatement)
    }

    return problemResponse(404, 'not_found')
  })
}

describe('StatementPage', () => {
  it('pinta el informe con la asociación, los saldos y las categorías', async () => {
    mockStatementApi()

    await renderWithProviders(<StatementPage />, { route: '/ledger/statement' })

    expect(await screen.findByText('Associació Inventada')).toBeInTheDocument()
    expect(
      await screen.findByRole('heading', { level: 1, name: t('Statement_Title') }),
    ).toBeInTheDocument()
    expect((screen.getAllByText(t('Statement_Balances_Bank'))).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Statement_Balances_Cash'))).length).toBeGreaterThan(0)
    expect(screen.getByText(t('Statement_Categories_MemberFees'))).toBeInTheDocument()
    expect(screen.getByText(t('Statement_Categories_Unclassified'))).toBeInTheDocument()
    expect((screen.getAllByText('Mantenimiento')).length).toBeGreaterThan(0)
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockStatementApi({ error: true })

    await renderWithProviders(<StatementPage />, { route: '/ledger/statement' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('pide el informe con el rango rápido elegido', async () => {
    const fetchMock = mockStatementApi()
    const user = userEvent.setup()

    await renderWithProviders(<StatementPage />, { route: '/ledger/statement' })
    await screen.findByText('Associació Inventada')

    await user.click(screen.getByRole('button', { name: t('Statement_Range_ThisYear') }))

    await waitFor(() => {
      const requests = requestsTo(fetchMock, '/api/v1/account-statement')
      const last = requests[requests.length - 1]
      expect(new URL(last.url).searchParams.get('range')).toBe('year')
    })
  })

  it('muestra el aviso cuando no hay datos en el periodo', async () => {
    mockStatementApi({
      statement: {
        ...inventedStatement,
        incomeTotals: [],
        expenseTotals: [],
        details: [],
      },
    })

    await renderWithProviders(<StatementPage />, { route: '/ledger/statement' })

    expect((await screen.findAllByText(t('Statement_Categories_Empty'))).length).toBe(2)
  })
})
