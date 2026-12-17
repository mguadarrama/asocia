import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router'

import { i18n } from '@/i18n'
import { ChargeDetailsPage } from '@/features/fees/admin/ChargeDetailsPage'
import { inventedCharge, installFeesApi, money } from '@/features/fees/admin/testUtils'
import { renderWithProviders } from '@/test/render'
import { emptyResponse, jsonResponse, problemResponse } from '@/test/fetch'

const payments = [
  {
    id: 11,
    amount: 4.5,
    paidOn: '2026-03-10',
    method: 'BankTransfer' as const,
    bankTransactionId: 7,
    notes: 'Pago del banco',
  },
  {
    id: 12,
    amount: 6,
    paidOn: '2026-03-12',
    method: 'Cash' as const,
    bankTransactionId: null,
    notes: null,
  },
]

function renderDetails() {
  return renderWithProviders(
    <Routes>
      <Route path="/fees/charges/:id" element={<ChargeDetailsPage />} />
      <Route path="/fees/charges" element={<div>charges-list</div>} />
    </Routes>,
    { route: '/fees/charges/1' },
  )
}

function mockDetails(charge = inventedCharge({ payments }), options: { error?: boolean } = {}) {
  return installFeesApi(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === '/api/v1/fee-charges/1' && request.method === 'GET') {
      return options.error ? problemResponse(500, 'internal.error') : jsonResponse(charge)
    }

    if (url.pathname === '/api/v1/fee-charges/1/payments/11/undo-reconciliation') {
      return emptyResponse()
    }
    if (url.pathname === '/api/v1/fee-charges/1/payments/12' && request.method === 'DELETE') {
      return emptyResponse()
    }
    if (url.pathname === '/api/v1/fee-charges/1/cancel') {
      return emptyResponse()
    }
    if (url.pathname === '/api/v1/receipts/21/cancel') {
      return emptyResponse()
    }

    return problemResponse(404, 'not_found')
  })
}

describe('ChargeDetailsPage', () => {
  it('pinta la cuota con sus pagos y el estado de cada uno', async () => {
    mockDetails()

    await renderDetails()

    expect(await screen.findByText('Marta Puig (11)')).toBeInTheDocument()
    expect(screen.getByText('Marzo 2026')).toBeInTheDocument()
    expect(screen.getAllByText(money(15, 'es')).length).toBeGreaterThan(0)
    expect(screen.getByText('Pago del banco')).toBeInTheDocument()

    expect(
      screen.getByRole('button', { name: i18n.t('Details_Action_UndoReconciliation', { ns: 'fees' }) }),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Action_RemovePayment', { ns: 'fees' }) }),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('link', { name: i18n.t('Action_RecordPayment', { ns: 'fees' }) }),
    ).toHaveAttribute('href', '/fees/charges/1/payment')
  })

  it('deshace la conciliación del pago del banco tras confirmar', async () => {
    const { requests } = mockDetails()
    const user = userEvent.setup()

    await renderDetails()
    await screen.findByText('Marta Puig (11)')

    await user.click(
      screen.getByRole('button', { name: i18n.t('Details_Action_UndoReconciliation', { ns: 'fees' }) }),
    )
    const dialog = await screen.findByRole('dialog')
    await user.click(
      within(dialog).getByRole('button', {
        name: i18n.t('Details_Action_UndoReconciliation', { ns: 'fees' }),
      }),
    )

    await waitFor(() =>
      expect(
        requests.some(
          (request) =>
            request.path === '/api/v1/fee-charges/1/payments/11/undo-reconciliation' &&
            request.method === 'POST',
        ),
      ).toBe(true),
    )
  })

  it('quita un pago hecho a mano tras confirmar', async () => {
    const { requests } = mockDetails()
    const user = userEvent.setup()

    await renderDetails()
    await screen.findByText('Marta Puig (11)')

    await user.click(
      screen.getByRole('button', { name: i18n.t('Action_RemovePayment', { ns: 'fees' }) }),
    )
    const dialog = await screen.findByRole('dialog')
    await user.click(
      within(dialog).getByRole('button', { name: i18n.t('Action_RemovePayment', { ns: 'fees' }) }),
    )

    await waitFor(() =>
      expect(
        requests.some(
          (request) =>
            request.path === '/api/v1/fee-charges/1/payments/12' && request.method === 'DELETE',
        ),
      ).toBe(true),
    )
  })

  it('anula la cuota con el motivo escrito', async () => {
    const { requests } = mockDetails(
      inventedCharge({ paid: 0, pending: 15, status: 'Pending', payments: [] }),
    )
    const user = userEvent.setup()

    await renderDetails()
    await screen.findByText('Marta Puig (11)')

    await user.type(
      screen.getByLabelText(i18n.t('Field_CancelReason', { ns: 'fees' })),
      'Duplicada',
    )
    await user.click(
      screen.getByRole('button', { name: i18n.t('Action_CancelCharge', { ns: 'fees' }) }),
    )
    const dialog = await screen.findByRole('dialog')
    expect(
      within(dialog).getByText(i18n.t('Details_Cancel_Confirm', { ns: 'fees' })),
    ).toBeInTheDocument()
    await user.click(
      within(dialog).getByRole('button', { name: i18n.t('Action_CancelCharge', { ns: 'fees' }) }),
    )

    await waitFor(() => {
      const cancelled = requests.find(
        (request) => request.path === '/api/v1/fee-charges/1/cancel' && request.method === 'POST',
      )
      expect(cancelled?.body).toEqual({ reason: 'Duplicada' })
    })
  })

  it('una cuota con pagos no se puede anular: explica que hay que quitarlos antes', async () => {
    mockDetails()

    await renderDetails()
    await screen.findByText('Marta Puig (11)')

    expect(
      screen.getByText(i18n.t('Details_Cancel_HasPayments', { ns: 'fees' })),
    ).toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: i18n.t('Action_CancelCharge', { ns: 'fees' }) }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByLabelText(i18n.t('Field_CancelReason', { ns: 'fees' })),
    ).not.toBeInTheDocument()
  })

  it('una cuota anulada no ofrece pagar ni anular y enseña el motivo', async () => {
    mockDetails(
      inventedCharge({
        status: 'Cancelled',
        cancelledAtUtc: '2026-01-20T10:00:00Z',
        cancelReason: 'Se aplazó',
        paid: 0,
        pending: 0,
        payments: [],
      }),
    )

    await renderDetails()

    expect(
      await screen.findByText(i18n.t('Details_NoPayments', { ns: 'fees' })),
    ).toBeInTheDocument()
    expect(screen.getByText(/Se aplazó/)).toBeInTheDocument()
    expect(
      screen.queryByRole('link', { name: i18n.t('Action_RecordPayment', { ns: 'fees' }) }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: i18n.t('Action_CancelCharge', { ns: 'fees' }) }),
    ).not.toBeInTheDocument()
  })

  it('traduce el error de la API al cargar la cuota', async () => {
    mockDetails(undefined, { error: true })

    await renderDetails()

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
  })

  it('pinta el recibo con su descarga y lo anula con motivo', async () => {
    const { requests } = mockDetails(
      inventedCharge({
        status: 'Paid',
        paid: 15,
        pending: 0,
        payments,
        receipt: {
          id: 21,
          number: '2026-0003',
          status: 'Issued',
          issuedAtUtc: '2026-03-12T10:00:00Z',
          cancelledAtUtc: null,
          cancelReason: null,
          isManualCancellation: false,
        },
      }),
    )
    const user = userEvent.setup()

    await renderDetails()

    expect(await screen.findByText(/2026-0003/)).toBeInTheDocument()
    expect(
      screen.getByRole('link', { name: i18n.t('Receipt_Download', { ns: 'fees' }) }),
    ).toHaveAttribute('href', '/api/v1/receipts/21/pdf')

    await user.click(
      screen.getByRole('button', { name: i18n.t('Receipt_Annul', { ns: 'fees' }) }),
    )
    const dialog = await screen.findByRole('dialog')
    await user.type(
      within(dialog).getByLabelText(i18n.t('Field_CancelReason', { ns: 'fees' })),
      'Duplicado en caja',
    )
    await user.click(
      within(dialog).getByRole('button', { name: i18n.t('Receipt_Annul', { ns: 'fees' }) }),
    )

    await waitFor(() =>
      expect(
        requests.some(
          (request) =>
            request.path === '/api/v1/receipts/21/cancel' &&
            request.method === 'POST' &&
            (request.body as { reason?: string })?.reason === 'Duplicado en caja',
        ),
      ).toBe(true),
    )
  })
})
