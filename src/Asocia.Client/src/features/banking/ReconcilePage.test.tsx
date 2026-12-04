import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import type { Role } from '@/api/me'
import { ReconcilePage } from '@/features/banking/ReconcilePage'
import {
  inventedBulkConfirm,
  inventedDone,
  inventedMemberSearch,
  inventedReconcileList,
  withCsrf,
} from '@/features/banking/testFixtures'
import { joinMonths } from '@/features/banking/format'
import type {
  ReconcileDone,
  ReconcileList,
  ReconcileMemberSearch,
} from '@/features/banking/types'
import { renderWithProviders } from '@/test/render'
import { installFetch, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'banking', ...options })
}

type MockOptions = {
  list?: ReconcileList
  listError?: boolean
  members?: ReconcileMemberSearch
  done?: ReconcileDone
  overpaymentOnce?: boolean
  roles?: Role[]
}

function mockReconcileApi(options?: MockOptions) {
  let confirmCalls = 0

  return installFetch(
    withCsrf(async (request) => {
      const url = new URL(request.url)
      const path = url.pathname

      if (path === '/api/v1/reconciliation' && request.method === 'GET') {
        if (options?.listError) {
          return problemResponse(500, 'internal.error')
        }

        return jsonResponse(options?.list ?? inventedReconcileList)
      }

      if (path === '/api/v1/reconciliation/501/members') {
        return jsonResponse(options?.members ?? inventedMemberSearch)
      }

      if (path === '/api/v1/reconciliation/501/confirm' && request.method === 'POST') {
        confirmCalls += 1
        if (options?.overpaymentOnce && confirmCalls === 1) {
          return problemResponse(409, 'banking.overpayment')
        }

        return jsonResponse(options?.done ?? inventedDone)
      }

      if (path === '/api/v1/reconciliation/501/not-a-fee') {
        return jsonResponse({
          ...inventedDone,
          status: 'NotAFee',
          memberName: null,
          concepts: [],
        })
      }

      if (path === '/api/v1/reconciliation/501/ignore') {
        return jsonResponse({
          ...inventedDone,
          status: 'Ignored',
          memberName: null,
          concepts: [],
        })
      }

      if (path === '/api/v1/reconciliation/501/undo') {
        return jsonResponse({
          ...inventedDone,
          status: 'Unreviewed',
          memberName: null,
          concepts: [],
        })
      }

      if (path === '/api/v1/reconciliation/confirm-all') {
        return jsonResponse(inventedBulkConfirm)
      }

      return problemResponse(404, 'not_found')
    }, options?.roles),
  )
}

async function renderPage() {
  return renderWithProviders(<ReconcilePage />, { route: '/banking/reconcile' })
}

describe('ReconcilePage', () => {
  it('pinta los ingresos pendientes con su sugerencia, meses y puntuación', async () => {
    mockReconcileApi()

    await renderPage()

    expect(
      await screen.findByText(/Júlia Ferrer Casals \(12\)/),
    ).toBeInTheDocument()
    expect(
      screen.getByText(
        t('Reconcile_CoversMonths', {
          p0: joinMonths(['2026-09-01', '2026-10-01'], 'es'),
        }),
      ),
    ).toBeInTheDocument()
    expect(screen.getByText(t('Reconcile_Confidence_High'))).toBeInTheDocument()
    expect(
      screen.getByText(
        (content) => content.includes('Puntuación') && content.includes('95'),
      ),
    ).toBeInTheDocument()
    expect(screen.getByText(t('Reconcile_NoSuggestion'))).toBeInTheDocument()
  })

  it('confirma con un toque el socio y el mes sugeridos', async () => {
    const fetchMock = mockReconcileApi()
    const user = userEvent.setup()

    await renderPage()

    await screen.findByText(/Júlia Ferrer Casals \(12\)/)
    await user.click(screen.getByRole('button', { name: t('Reconcile_Action_Confirm') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/reconciliation/501/confirm')).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/reconciliation/501/confirm')[0]
    expect(await request.json()).toEqual({
      memberId: 7,
      chargeIds: [],
      chosenMonth: '2026-10-01',
      extraChargeIds: [],
      learnAlias: true,
      allowOverpayment: false,
    })

    expect(
      await screen.findByText(
        t('Reconcile_MatchedSummary', { p0: 'Júlia Ferrer Casals', p1: 'octubre de 2026' }),
      ),
    ).toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/reconciliation')).toHaveLength(1)
  })

  it('marca un ingreso como no cuota', async () => {
    const fetchMock = mockReconcileApi()
    const user = userEvent.setup()

    await renderPage()

    await screen.findByText(/Júlia Ferrer Casals \(12\)/)
    await user.click(
      screen.getAllByRole('button', { name: t('Reconcile_Action_NotAFee') })[0],
    )

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/reconciliation/501/not-a-fee')).toHaveLength(1)
    })
    expect(await screen.findByText(/Marcado como no cuota/)).toBeInTheDocument()
    expect(
      screen.getByRole('link', { name: t('Reconcile_LinkClassify') }),
    ).toHaveAttribute('href', '/ledger/classify')
  })

  it('ignora un ingreso', async () => {
    const fetchMock = mockReconcileApi()
    const user = userEvent.setup()

    await renderPage()

    await screen.findByText(/Júlia Ferrer Casals \(12\)/)
    await user.click(
      screen.getAllByRole('button', { name: t('Reconcile_Action_Ignore') })[0],
    )

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/reconciliation/501/ignore')).toHaveLength(1)
    })
    expect(await screen.findByText(t('Reconcile_IgnoredSummary'))).toBeInTheDocument()
  })

  it('deshace una confirmación y vuelve a enseñar el ingreso pendiente', async () => {
    const fetchMock = mockReconcileApi()
    const user = userEvent.setup()

    await renderPage()

    await screen.findByText(/Júlia Ferrer Casals \(12\)/)
    await user.click(screen.getByRole('button', { name: t('Reconcile_Action_Confirm') }))
    await screen.findByText(t('Reconcile_MatchedSummary', { p0: 'Júlia Ferrer Casals', p1: 'octubre de 2026' }))

    await user.click(screen.getByRole('button', { name: t('Reconcile_Action_Undo') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/reconciliation/501/undo')).toHaveLength(1)
    })
    expect(
      await screen.findByRole('button', { name: t('Reconcile_Action_Confirm') }),
    ).toBeInTheDocument()
  })

  it('busca otro socio y asigna el ingreso con su mes', async () => {
    const fetchMock = mockReconcileApi()
    const user = userEvent.setup()

    await renderPage()

    await screen.findByText(/Júlia Ferrer Casals \(12\)/)
    await user.click(screen.getAllByText(t('Reconcile_Action_AssignOther'))[0])

    const searchInput = screen.getAllByLabelText(t('Reconcile_Search'))[0]
    const form = searchInput.closest('form') as HTMLFormElement
    await user.type(searchInput, 'Pau')
    await user.click(within(form).getByRole('button', { name: t('Reconcile_Search') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/reconciliation/501/members')).toHaveLength(1)
    })
    expect(await screen.findByText(/Pau Vidal Rius \(13\)/)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: t('Reconcile_Action_Assign') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/reconciliation/501/confirm')).toHaveLength(1)
    })
    const request = requestsTo(fetchMock, '/api/v1/reconciliation/501/confirm')[0]
    expect(await request.json()).toMatchObject({
      memberId: 8,
      chosenMonth: '2026-10-01',
    })
  })

  it('confirma de golpe los muy probables tras confirmar el aviso', async () => {
    const fetchMock = mockReconcileApi()
    const user = userEvent.setup()

    await renderPage()

    await screen.findByText(/Júlia Ferrer Casals \(12\)/)
    const label = t('Reconcile_Action_ConfirmAll', { p0: 1 })
    await user.click(screen.getByRole('button', { name: label }))

    const dialog = await screen.findByRole('dialog')
    expect(
      within(dialog).getByText(t('Reconcile_ConfirmAll_Confirm', { p0: 1 })),
    ).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: label }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/reconciliation/confirm-all')).toHaveLength(1)
    })
    const request = requestsTo(fetchMock, '/api/v1/reconciliation/confirm-all')[0]
    expect(await request.json()).toEqual({ accountId: 1 })
    expect(
      await screen.findByText(
        t('Reconcile_ConfirmAll_Done', {
          p0: inventedBulkConfirm.confirmed,
          p1: inventedBulkConfirm.skipped,
        }),
      ),
    ).toBeInTheDocument()
  })

  it('avisa del pago de más y permite reintentarlo aceptándolo', async () => {
    const fetchMock = mockReconcileApi({ overpaymentOnce: true })
    const user = userEvent.setup()

    await renderPage()

    await screen.findByText(/Júlia Ferrer Casals \(12\)/)
    await user.click(screen.getByRole('button', { name: t('Reconcile_Action_Confirm') }))

    expect(
      await screen.findByText(i18n.t('errors.banking.overpayment', { ns: 'common' })),
    ).toBeInTheDocument()
    await user.click(
      screen.getByRole('button', { name: t('Reconcile_Action_RetryOverpayment') }),
    )

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/reconciliation/501/confirm')).toHaveLength(2)
    })
    const retry = requestsTo(fetchMock, '/api/v1/reconciliation/501/confirm')[1]
    expect(await retry.json()).toMatchObject({ allowOverpayment: true })
  })

  it('muestra el estado vacío cuando no hay pendientes', async () => {
    mockReconcileApi({
      list: { ...inventedReconcileList, rows: [], totalPending: 0, confirmableCount: 0 },
    })

    await renderPage()

    expect(await screen.findByText(t('Reconcile_Empty'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockReconcileApi({ listError: true })

    await renderPage()

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })
})

describe('Revisar ingresos en modo consulta', () => {
  const readOnlyRoles: Role[] = ['Secretary', 'President']

  it.each(readOnlyRoles)('%s ve las propuestas sin botones de operar', async (role) => {
    const fetchMock = mockReconcileApi({ roles: [role] })

    await renderPage()

    await screen.findByText(/Júlia Ferrer Casals \(12\)/)
    expect(screen.getByText(t('Reconcile_Confidence_High'))).toBeInTheDocument()

    expect(
      screen.queryByRole('button', { name: t('Reconcile_Action_Confirm') }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: t('Reconcile_Action_NotAFee') }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: t('Reconcile_Action_Ignore') }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: t('Reconcile_Action_ConfirmAll', { p0: 1 }) }),
    ).not.toBeInTheDocument()
    expect(screen.queryByText(t('Reconcile_Action_AssignOther'))).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: t('Reconcile_Action_Assign') }),
    ).not.toBeInTheDocument()

    // Sin rol de tesorería no se piden las cuotas del mes.
    expect(requestsTo(fetchMock, '/api/v1/fee-charges/ensure-due')).toHaveLength(0)
  })
})
