import { describe, expect, it } from 'vitest'
import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import type { MyFees } from '@/features/fees/useMyFees'
import { HomePage } from '@/features/home/HomePage'
import { renderWithProviders } from '@/test/render'
import { installFetch, inventedMe, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

const pendingFees: MyFees = {
  totalPending: 25.5,
  rows: [
    {
      id: 1,
      memberId: 1,
      memberNumber: 7,
      memberName: 'Marta Puig',
      feeTypeName: 'Cuota mensual',
      concept: 'Cuota de marzo de 2026',
      periodStart: '2026-03-01',
      periodEnd: '2026-03-31',
      amount: 15,
      dueDate: '2026-03-31',
      cancelledAtUtc: null,
      cancelReason: null,
      paid: 0,
      pending: 15,
      status: 'Pending',
      overdue: false,
      payments: [],
    },
    {
      id: 2,
      memberId: 1,
      memberNumber: 7,
      memberName: 'Marta Puig',
      feeTypeName: 'Cuota mensual',
      concept: 'Cuota de febrero de 2026',
      periodStart: '2026-02-01',
      periodEnd: '2026-02-28',
      amount: 15,
      dueDate: '2026-02-28',
      cancelledAtUtc: null,
      cancelReason: null,
      paid: 4.5,
      pending: 10.5,
      status: 'PartiallyPaid',
      overdue: true,
      payments: [],
    },
  ],
}

type FeesAnswer = 'ok' | 'empty' | 'error'

function mockHome(roles: string[], answer: FeesAnswer = 'ok') {
  let calls = 0
  return installFetch(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/me') {
      return jsonResponse({ ...inventedMe, roles })
    }

    if (path === '/api/v1/me/fees') {
      calls += 1
      if (answer === 'error' && calls === 1) {
        return problemResponse(500, 'internal.error')
      }
      if (answer === 'empty') {
        return jsonResponse({ rows: [], totalPending: 0 })
      }
      return jsonResponse(pendingFees)
    }

    return problemResponse(404, 'not_found')
  })
}

describe('HomePage', () => {
  it('saluda por su nombre y resume las cuotas pendientes', async () => {
    mockHome([])

    await renderWithProviders(<HomePage />)

    expect(
      await screen.findByText(i18n.t('Home_Greeting', { ns: 'common', p0: 'Marta Puig' })),
    ).toBeInTheDocument()
    expect(screen.getByText(i18n.t('Home_MyFees_Title', { ns: 'common' }))).toBeInTheDocument()
    expect(screen.getByText(/25,50/)).toBeInTheDocument()
    expect(
      screen.getByText(i18n.t('Home_MyFees_Count', { ns: 'common', count: 2 })),
    ).toBeInTheDocument()

    const link = screen.getByRole('link', { name: i18n.t('Home_MyFees_Link', { ns: 'common' }) })
    expect(link).toHaveAttribute('href', '/my-fees')
  })

  it('no enseña accesos directos a un socio sin rol de Junta', async () => {
    mockHome([])

    await renderWithProviders(<HomePage />)

    await screen.findByText(i18n.t('Home_MyFees_Title', { ns: 'common' }))
    expect(
      screen.queryByRole('navigation', { name: i18n.t('Home_QuickLinks', { ns: 'common' }) }),
    ).not.toBeInTheDocument()
  })

  it('enseña al tesorero solo los accesos de tesorería y socios', async () => {
    mockHome(['Treasurer'])

    await renderWithProviders(<HomePage />)

    const nav = await screen.findByRole('navigation', {
      name: i18n.t('Home_QuickLinks', { ns: 'common' }),
    })

    expect(
      within(nav).getByRole('heading', { name: i18n.t('Nav_Members', { ns: 'members' }) }),
    ).toBeInTheDocument()
    expect(
      within(nav).getByRole('link', { name: i18n.t('Reconcile_Title', { ns: 'banking' }) }),
    ).toHaveAttribute('href', '/banking/reconcile')
    expect(
      within(nav).getByRole('link', { name: i18n.t('Charges_Index_Title', { ns: 'fees' }) }),
    ).toHaveAttribute('href', '/fees/charges')
    expect(
      within(nav).queryByRole('link', { name: i18n.t('Nav_Settings', { ns: 'settings' }) }),
    ).not.toBeInTheDocument()
  })

  it('enseña al administrador los accesos de configuración', async () => {
    mockHome(['Admin'])

    await renderWithProviders(<HomePage />)

    const nav = await screen.findByRole('navigation', {
      name: i18n.t('Home_QuickLinks', { ns: 'common' }),
    })
    expect(
      within(nav).getByRole('link', { name: i18n.t('Nav_Roles', { ns: 'settings' }) }),
    ).toHaveAttribute('href', '/settings/roles')
  })

  it('muestra el estado vacío cuando no hay cuotas', async () => {
    mockHome([], 'empty')

    await renderWithProviders(<HomePage />)

    expect(
      await screen.findByText(i18n.t('Home_MyFees_None', { ns: 'common' })),
    ).toBeInTheDocument()
  })

  it('traduce el error de la API y deja reintentar', async () => {
    const fetchMock = mockHome([], 'error')
    const user = userEvent.setup()

    await renderWithProviders(<HomePage />)

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }))

    expect(
      await screen.findByText(i18n.t('Home_MyFees_Count', { ns: 'common', count: 2 })),
    ).toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/me/fees')).toHaveLength(2)
  })
})
