import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { RulesPage } from '@/features/ledger/RulesPage'
import { inventedRules, mockLedgerApi } from '@/features/ledger/testFixtures'
import { renderWithProviders } from '@/test/render'
import { emptyResponse, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'ledger', ...options })
}

function mockRulesApi(options?: { list?: typeof inventedRules; error?: boolean }) {
  return mockLedgerApi(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/category-rules' && request.method === 'GET') {
      if (options?.error) {
        return problemResponse(500, 'internal.error')
      }

      return jsonResponse(options?.list ?? inventedRules)
    }

    if (path === '/api/v1/category-rules/31/category') {
      return emptyResponse(204)
    }

    if (path === '/api/v1/category-rules/31') {
      return emptyResponse(204)
    }

    return problemResponse(404, 'not_found')
  })
}

describe('RulesPage', () => {
  it('pinta las reglas aprendidas', async () => {
    mockRulesApi()

    await renderWithProviders(<RulesPage />, { route: '/ledger/rules' })

    expect((await screen.findAllByText('REBUT DOMICILIAT')).length).toBeGreaterThan(0)
    expect((screen.getAllByText('ENDESA')).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Rules_AnyDetails'))).length).toBeGreaterThan(0)
  })

  it('muestra el estado vacío', async () => {
    mockRulesApi({ list: { items: [] } })

    await renderWithProviders(<RulesPage />, { route: '/ledger/rules' })

    expect(await screen.findByText(t('Rules_Empty'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockRulesApi({ error: true })

    await renderWithProviders(<RulesPage />, { route: '/ledger/rules' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('cambia la categoría de una regla', async () => {
    const fetchMock = mockRulesApi()
    const user = userEvent.setup()

    await renderWithProviders(<RulesPage />, { route: '/ledger/rules' })
    await screen.findAllByText('REBUT DOMICILIAT')

    await user.selectOptions(screen.getAllByLabelText(t('Action_ChangeCategory'))[0], '1')
    await user.click(screen.getAllByRole('button', { name: t('Action_Save') })[0])

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/category-rules/31/category').length).toBe(1)
    })

    const put = requestsTo(fetchMock, '/api/v1/category-rules/31/category')[0]
    expect(await put.json()).toEqual({ categoryId: 1 })
  })

  it('borra una regla después de confirmarlo', async () => {
    const fetchMock = mockRulesApi()
    const user = userEvent.setup()

    await renderWithProviders(<RulesPage />, { route: '/ledger/rules' })
    await screen.findAllByText('REBUT DOMICILIAT')

    await user.click(screen.getAllByRole('button', { name: t('Action_Delete') })[0])
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText(t('Confirm_Delete'))).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: t('Action_Delete') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/category-rules/31')[0]?.method).toBe('DELETE')
    })
  })
})
