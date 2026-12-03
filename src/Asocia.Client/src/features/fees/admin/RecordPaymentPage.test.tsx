import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router'

import { i18n } from '@/i18n'
import { RecordPaymentPage } from '@/features/fees/admin/RecordPaymentPage'
import { inventedCharge, installFeesApi } from '@/features/fees/admin/testUtils'
import { renderWithProviders } from '@/test/render'
import { jsonResponse, problemResponse } from '@/test/fetch'

function renderPage() {
  return renderWithProviders(
    <Routes>
      <Route path="/fees/charges/:id/payment" element={<RecordPaymentPage />} />
      <Route path="/fees/charges/:id" element={<div>charge-details</div>} />
    </Routes>,
    { route: '/fees/charges/1/payment' },
  )
}

function mockPayment(options: {
  charge?: ReturnType<typeof inventedCharge>
  error?: boolean
  overpaymentFirst?: boolean
} = {}) {
  let posts = 0
  return installFeesApi(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === '/api/v1/fee-charges/1/payment-form' && request.method === 'GET') {
      if (options.error) {
        return problemResponse(500, 'internal.error')
      }
      return jsonResponse({
        charge: options.charge ?? inventedCharge(),
        suggestedAmount: 10.5,
        today: '2026-03-31',
      })
    }

    if (url.pathname === '/api/v1/fee-charges/1/payments' && request.method === 'POST') {
      posts += 1
      if (options.overpaymentFirst && posts === 1) {
        return problemResponse(409, 'fees.overpayment')
      }
      return jsonResponse(
        {
          id: 99,
          amount: 10.5,
          paidOn: '2026-03-31',
          method: 'Cash',
          bankTransactionId: null,
          notes: null,
        },
        201,
      )
    }

    return problemResponse(404, 'not_found')
  })
}

describe('RecordPaymentPage', () => {
  it('llega con el importe pendiente y registra el pago con su cuerpo', async () => {
    const { requests } = mockPayment()
    const user = userEvent.setup()

    await renderPage()

    const amount = await screen.findByLabelText(i18n.t('Field_ChargeAmount', { ns: 'fees' }))
    expect(amount).toHaveValue('10,50')
    expect(screen.getByLabelText(i18n.t('Field_PaidOn', { ns: 'fees' }))).toHaveValue(
      '2026-03-31',
    )
    expect(screen.getByLabelText(i18n.t('Field_Method', { ns: 'fees' }))).toHaveValue('Cash')

    await user.type(screen.getByLabelText(i18n.t('Field_Notes', { ns: 'fees' })), 'Pagado en mano')
    await user.click(screen.getByRole('button', { name: i18n.t('Action_Save', { ns: 'fees' }) }))

    expect(await screen.findByText('charge-details')).toBeInTheDocument()

    const posted = requests.find(
      (request) => request.path === '/api/v1/fee-charges/1/payments' && request.method === 'POST',
    )
    expect(posted?.body).toEqual({
      amount: 10.5,
      paidOn: '2026-03-31',
      method: 'Cash',
      notes: 'Pagado en mano',
      allowOverpayment: false,
    })
  })

  it('traduce el aviso de pago de más y lo permite al marcar la casilla', async () => {
    const { requests } = mockPayment({ overpaymentFirst: true })
    const user = userEvent.setup()

    await renderPage()
    await screen.findByLabelText(i18n.t('Field_ChargeAmount', { ns: 'fees' }))

    const submit = screen.getByRole('button', { name: i18n.t('Action_Save', { ns: 'fees' }) })
    await user.click(submit)

    expect(
      await screen.findByText(i18n.t('errors.fees.overpayment', { ns: 'common' })),
    ).toBeInTheDocument()

    await user.click(
      screen.getByRole('checkbox', { name: i18n.t('Field_AllowOverpayment', { ns: 'fees' }) }),
    )
    await user.click(submit)

    expect(await screen.findByText('charge-details')).toBeInTheDocument()

    const posted = requests.filter(
      (request) => request.path === '/api/v1/fee-charges/1/payments' && request.method === 'POST',
    )
    expect(posted).toHaveLength(2)
    expect(posted[1].body).toMatchObject({ allowOverpayment: true })
  })

  it('una cuota anulada vuelve a su ficha sin formulario', async () => {
    mockPayment({ charge: inventedCharge({ status: 'Cancelled', cancelledAtUtc: '2026-01-20T10:00:00Z' }) })

    await renderPage()

    expect(await screen.findByText('charge-details')).toBeInTheDocument()
  })

  it('traduce el error de la API al cargar el formulario', async () => {
    mockPayment({ error: true })

    await renderPage()

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
  })
})
