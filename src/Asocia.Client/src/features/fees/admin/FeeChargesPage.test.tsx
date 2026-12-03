import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { FeeChargesPage } from '@/features/fees/admin/FeeChargesPage'
import { inventedCharge, installFeesApi, money } from '@/features/fees/admin/testUtils'
import { renderWithProviders } from '@/test/render'
import { jsonResponse, problemResponse } from '@/test/fetch'

const feeTypeOption = {
  id: 1,
  name: 'Cuota mensual',
  kind: 'Periodic' as const,
  period: 'Monthly' as const,
  defaultAmount: 15,
}

function mockCharges(answer: 'ok' | 'empty' | 'error' = 'ok', next: 'ok' | 'empty' = 'ok') {
  let calls = 0
  return installFeesApi(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === '/api/v1/fee-charges' && request.method === 'GET') {
      calls += 1
      const current = calls === 1 ? answer : next
      if (current === 'error') {
        return problemResponse(500, 'internal.error')
      }

      return jsonResponse({
        status: url.searchParams.get('status') ?? 'open',
        feeTypes: [feeTypeOption],
        rows:
          current === 'empty'
            ? []
            : [
                inventedCharge(),
                inventedCharge({
                  id: 2,
                  memberId: 4,
                  memberNumber: 12,
                  memberName: 'Jordi Sala',
                  concept: 'Derrama del tejado',
                  periodStart: null,
                  periodEnd: null,
                  amount: 40,
                  paid: 0,
                  pending: 40,
                  dueDate: '2026-04-15',
                  status: 'Pending',
                  overdue: false,
                }),
              ],
        totals: { count: 2, amount: 55, paid: 4.5, pending: 50.5 },
      })
    }

    return problemResponse(404, 'not_found')
  })
}

describe('FeeChargesPage', () => {
  it('pinta las cuotas, el concepto del mes y los totales', async () => {
    mockCharges()

    await renderWithProviders(<FeeChargesPage />, { route: '/fees/charges' })

    const table = await screen.findByRole('table')
    const rows = within(table).getAllByRole('row')
    expect(rows).toHaveLength(3)

    expect(within(rows[1]).getByText('Marta Puig (11)')).toBeInTheDocument()
    expect(within(rows[1]).getByText('Marzo 2026')).toBeInTheDocument()
    expect(within(rows[1]).getByText(money(10.5, 'es'))).toBeInTheDocument()
    expect(within(rows[1]).getByText(/vencida/)).toBeInTheDocument()

    expect(
      screen.getByText(
        i18n.t('Charges_Totals', {
          ns: 'fees',
          p0: 2,
          p1: money(55, 'es'),
          p2: money(4.5, 'es'),
          p3: money(50.5, 'es'),
        }),
      ),
    ).toBeInTheDocument()
  })

  it('exporta con los filtros de la lista y enlaza a la ficha', async () => {
    mockCharges()

    await renderWithProviders(<FeeChargesPage />, { route: '/fees/charges' })

    const table = await screen.findByRole('table')
    expect(
      screen.getByRole('link', { name: i18n.t('Action_Export', { ns: 'fees' }) }),
    ).toHaveAttribute('href', '/api/v1/fee-charges/export?status=open')

    const details = within(table).getAllByRole('link', { name: i18n.t('Action_Details', { ns: 'fees' }) })
    expect(details[0]).toHaveAttribute('href', '/fees/charges/1')

    expect(within(table).getByRole('link', { name: 'Marta Puig (11)' })).toHaveAttribute(
      'href',
      '/fees/members/3',
    )
  })

  it('muestra el estado vacío cuando no hay cuotas con esos filtros', async () => {
    mockCharges('empty')

    await renderWithProviders(<FeeChargesPage />, { route: '/fees/charges' })

    expect(
      await screen.findByText(i18n.t('Charges_Empty', { ns: 'fees' })),
    ).toBeInTheDocument()
  })

  it('traduce el error de la API y vuelve a pedir la lista', async () => {
    const { requests } = mockCharges('error', 'ok')
    const user = userEvent.setup()

    await renderWithProviders(<FeeChargesPage />, { route: '/fees/charges' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }))

    expect(await screen.findByRole('table')).toBeInTheDocument()
    expect(
      requests.filter(
        (request) => request.path === '/api/v1/fee-charges' && request.method === 'GET',
      ),
    ).toHaveLength(2)
  })

  it('filtra por estado con los parámetros de la URL', async () => {
    const { requests } = mockCharges()
    const user = userEvent.setup()

    await renderWithProviders(<FeeChargesPage />, { route: '/fees/charges' })
    await screen.findByRole('table')

    await user.selectOptions(
      screen.getByLabelText(i18n.t('Charges_Filter_Status', { ns: 'fees' })),
      'paid',
    )
    await user.click(
      screen.getByRole('button', { name: i18n.t('Charges_Filter_Button', { ns: 'fees' }) }),
    )

    await waitFor(() =>
      expect(
        requests.some(
          (request) =>
            request.path === '/api/v1/fee-charges' && request.search === '?status=paid',
        ),
      ).toBe(true),
    )
  })
})
