import { describe, expect, it } from 'vitest'
import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router'

import { i18n } from '@/i18n'
import { MemberChargesPage } from '@/features/fees/admin/MemberChargesPage'
import { inventedCharge, installFeesApi, money } from '@/features/fees/admin/testUtils'
import { renderWithProviders } from '@/test/render'
import { jsonResponse, problemResponse } from '@/test/fetch'

function renderPage() {
  return renderWithProviders(
    <Routes>
      <Route path="/fees/members/:memberId" element={<MemberChargesPage />} />
    </Routes>,
    { route: '/fees/members/3' },
  )
}

function mockMember(answer: 'ok' | 'empty' | 'error' = 'ok', next: 'ok' | 'empty' = 'ok') {
  let calls = 0
  return installFeesApi(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === '/api/v1/fee-charges/by-member/3' && request.method === 'GET') {
      calls += 1
      const current = calls === 1 ? answer : next
      if (current === 'error') {
        return problemResponse(500, 'internal.error')
      }

      return jsonResponse({
        memberId: 3,
        memberNumber: 11,
        memberName: 'Marta Puig',
        rows:
          current === 'empty'
            ? []
            : [
                inventedCharge({
                  status: 'Paid',
                  paid: 15,
                  pending: 0,
                  receipt: {
                    id: 31,
                    number: '2026-0009',
                    status: 'Issued',
                    issuedAtUtc: '2026-03-12T10:00:00Z',
                    cancelledAtUtc: null,
                    cancelReason: null,
                    isManualCancellation: false,
                  },
                }),
              ],
        totalPending: current === 'empty' ? 0 : 10.5,
      })
    }

    return problemResponse(404, 'not_found')
  })
}

describe('MemberChargesPage', () => {
  it('pinta las cuotas del socio con su total pendiente', async () => {
    mockMember()

    await renderPage()

    expect(
      await screen.findByText(
        i18n.t('ByMember_Subtitle', { ns: 'fees', p0: 'Marta Puig (11)' }),
      ),
    ).toBeInTheDocument()

    const table = screen.getByRole('table')
    const rows = within(table).getAllByRole('row')
    expect(rows).toHaveLength(2)
    expect(within(rows[1]).getByText('Marzo 2026')).toBeInTheDocument()
    // La cuota de este socio está pagada y tiene recibo (2026-0009) con
    // descarga; el total pendiente sigue siendo el de la suma (10.5 en el
    // mock, aunque esta fila no debe nada: manda el total del servidor).
    expect(within(rows[1]).getByText(/2026-0009/)).toBeInTheDocument()
    expect(
      within(rows[1]).getByRole('link', { name: i18n.t('Receipt_Download', { ns: 'fees' }) }),
    ).toHaveAttribute('href', '/api/v1/receipts/31/pdf')
    expect(
      within(rows[1]).getByRole('button', { name: i18n.t('Receipt_Annul', { ns: 'fees' }) }),
    ).toBeInTheDocument()
    expect(
      within(rows[1]).getByRole('link', { name: i18n.t('Action_Details', { ns: 'fees' }) }),
    ).toHaveAttribute('href', '/fees/charges/1')

    expect(
      screen.getByText(
        i18n.t('RecordPayment_Pending', { ns: 'fees', p0: money(10.5, 'es') }),
      ),
    ).toBeInTheDocument()
  })

  it('muestra el estado vacío cuando el socio no tiene cuotas', async () => {
    mockMember('empty')

    await renderPage()

    expect(
      await screen.findByText(i18n.t('Charges_Empty', { ns: 'fees' })),
    ).toBeInTheDocument()
  })

  it('traduce el error de la API y vuelve a pedir las cuotas', async () => {
    const { requests } = mockMember('error', 'ok')
    const user = userEvent.setup()

    await renderPage()

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }))

    expect(await screen.findByRole('table')).toBeInTheDocument()
    expect(
      requests.filter(
        (request) =>
          request.path === '/api/v1/fee-charges/by-member/3' && request.method === 'GET',
      ),
    ).toHaveLength(2)
  })
})
