import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { ClassifyPage } from '@/features/ledger/ClassifyPage'
import {
  inventedClassification,
  mockLedgerApi,
} from '@/features/ledger/testFixtures'
import { renderWithProviders } from '@/test/render'
import { emptyResponse, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'ledger', ...options })
}

function mockClassifyApi(options?: {
  queue?: typeof inventedClassification
  error?: boolean
}) {
  return mockLedgerApi(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/ledger-movements/pending') {
      if (options?.error) {
        return problemResponse(500, 'internal.error')
      }

      return jsonResponse(options?.queue ?? inventedClassification)
    }

    if (path === '/api/v1/ledger-movements/501/classify') {
      return emptyResponse(204)
    }

    if (path === '/api/v1/ledger-movements/501/unclassify') {
      return emptyResponse(204)
    }

    if (path === '/api/v1/ledger-movements/classify-suggestions') {
      return jsonResponse({ classified: 2 })
    }

    return problemResponse(404, 'not_found')
  })
}

describe('ClassifyPage', () => {
  it('pinta los pendientes, la sugerencia y el recuento', async () => {
    mockClassifyApi()

    await renderWithProviders(<ClassifyPage />, { route: '/ledger/classify' })

    expect((await screen.findAllByText('REBUT DOMICILIAT')).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Classify_Badge_Suggested'))).length).toBeGreaterThan(0)
    expect((screen.getAllByText('Mantenimiento')).length).toBeGreaterThan(0)
    expect(screen.getByText(t('Classify_PendingCount', { p0: 3 }))).toBeInTheDocument()
  })

  it('muestra el estado vacío', async () => {
    mockClassifyApi({
      queue: { ...inventedClassification, cards: [], totalPending: 0, suggestedCount: 0 },
    })

    await renderWithProviders(<ClassifyPage />, { route: '/ledger/classify' })

    expect(await screen.findByText(t('Classify_Empty'))).toBeInTheDocument()
  })

  it('avisa cuando todavía no hay cuentas', async () => {
    mockClassifyApi({ queue: { ...inventedClassification, accounts: [], accountId: null } })

    await renderWithProviders(<ClassifyPage />, { route: '/ledger/classify' })

    expect(await screen.findByText(t('Classify_NoAccounts'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockClassifyApi({ error: true })

    await renderWithProviders(<ClassifyPage />, { route: '/ledger/classify' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('clasifica un movimiento y permite deshacerlo', async () => {
    const fetchMock = mockClassifyApi()
    const user = userEvent.setup()

    await renderWithProviders(<ClassifyPage />, { route: '/ledger/classify' })
    await screen.findAllByText('REBUT DOMICILIAT')

    await user.click(screen.getByRole('button', { name: t('Action_Classify') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/ledger-movements/501/classify').length).toBe(1)
    })

    const post = requestsTo(fetchMock, '/api/v1/ledger-movements/501/classify')[0]
    expect(await post.json()).toEqual({ categoryId: 3, learn: 'MovementAndDetails' })
    expect(await screen.findByText(t('Classify_Done', { p0: 'Mantenimiento' }))).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: t('Action_Undo') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/ledger-movements/501/unclassify').length).toBe(1)
    })
  })

  it('aplica todas las sugerencias después de confirmarlo', async () => {
    const fetchMock = mockClassifyApi()
    const user = userEvent.setup()

    await renderWithProviders(<ClassifyPage />, { route: '/ledger/classify' })
    await screen.findAllByText('REBUT DOMICILIAT')

    await user.click(
      screen.getByRole('button', { name: t('Classify_ApplyAll', { p0: 2 }) }),
    )
    const dialog = await screen.findByRole('dialog')
    await user.click(
      within(dialog).getByRole('button', { name: t('Classify_ApplyAll', { p0: 2 }) }),
    )

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/ledger-movements/classify-suggestions').length,
      ).toBe(1)
    })
    expect(
      await screen.findByText(t('Classify_ApplyAll_Done', { p0: 2 })),
    ).toBeInTheDocument()
  })
})
