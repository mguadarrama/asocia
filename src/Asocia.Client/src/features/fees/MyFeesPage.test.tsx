import { describe, expect, it } from 'vitest'
import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { formatDate, formatMoney, formatPeriod } from '@/features/fees/format'
import { MyFeesPage } from '@/features/fees/MyFeesPage'
import type { MyFees } from '@/features/fees/useMyFees'
import { renderWithProviders } from '@/test/render'
import { installFetch, inventedMe, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

/**
 * Testing Library normaliza el texto del DOM (el espacio duro de Intl pasa a
 * ser un espacio normal), así que el valor esperado se normaliza igual.
 */
function money(value: number, language: string): string {
  return formatMoney(value, language).replace(/\u00a0/g, ' ')
}

const fees: MyFees = {
  totalPending: 10.5,
  rows: [
    {
      id: 1,
      concept: 'Cuota de enero de 2026',
      periodStart: '2026-01-01',
      periodEnd: '2026-01-31',
      amount: 15,
      dueDate: '2026-01-31',
      paid: 15,
      pending: 0,
      status: 'Paid',
      overdue: false,
      receipt: {
        id: 11,
        number: '2026-0007',
        status: 'Issued',
        issuedAtUtc: '2026-02-01T10:00:00Z',
        cancelledAtUtc: null,
        cancelReason: null,
        isManualCancellation: false,
      },
    },
    {
      id: 2,
      concept: 'Cuota de marzo de 2026',
      periodStart: '2026-03-01',
      periodEnd: '2026-03-31',
      amount: 15,
      dueDate: '2026-03-31',
      paid: 4.5,
      pending: 10.5,
      status: 'PartiallyPaid',
      overdue: true,
      receipt: null,
    },
    {
      id: 3,
      concept: 'Derrama del tejado',
      periodStart: null,
      periodEnd: null,
      amount: 15,
      dueDate: '2026-02-15',
      paid: 0,
      pending: 15,
      status: 'Cancelled',
      overdue: false,
      receipt: null,
    },
  ],
}

function mockFees(firstAnswer: 'ok' | 'error' | 'empty' = 'ok', nextAnswer: 'ok' | 'empty' = 'ok') {
  let calls = 0
  return installFetch(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/me') {
      return jsonResponse(inventedMe)
    }

    if (path === '/api/v1/me/fees') {
      calls += 1
      const answer = calls === 1 ? firstAnswer : nextAnswer

      if (answer === 'error') {
        return problemResponse(500, 'internal.error')
      }
      if (answer === 'empty') {
        return jsonResponse({ rows: [], totalPending: 0 })
      }
      return jsonResponse(fees)
    }

    return problemResponse(404, 'not_found')
  })
}

describe('MyFeesPage', () => {
  it('pinta sus cuotas con las pendientes primero y el dinero del idioma', async () => {
    mockFees()

    await renderWithProviders(<MyFeesPage />)

    const table = await screen.findByRole('table')
    const rows = within(table).getAllByRole('row')

    // Cabecera + tres cuotas: marzo (parcial) antes que enero (pagada).
    expect(rows).toHaveLength(4)
    expect(within(rows[1]).getByText('Cuota de marzo de 2026')).toBeInTheDocument()
    expect(within(rows[2]).getByText('Cuota de enero de 2026')).toBeInTheDocument()
    expect(within(rows[3]).getByText('Derrama del tejado')).toBeInTheDocument()

    expect(within(rows[1]).getByText(formatPeriod('2026-03-01', '2026-03-31', 'es'))).toBeInTheDocument()
    expect(within(rows[1]).getByText(formatDate('2026-03-31', 'es'))).toBeInTheDocument()
    expect(within(rows[1]).getAllByText(money(15, 'es')).length).toBeGreaterThan(0)
    expect(within(rows[1]).getByText(money(4.5, 'es'))).toBeInTheDocument()
    expect(within(rows[1]).getByText(money(10.5, 'es'))).toBeInTheDocument()
    expect(within(rows[1]).getByText(/Parcial/)).toBeInTheDocument()

    expect(screen.getAllByText(money(10.5, 'es')).length).toBeGreaterThan(0)
    expect(
      screen.getByText(i18n.t('MyFees_PendingCount', { ns: 'fees', count: 1 })),
    ).toBeInTheDocument()
  })

  it('formatea el dinero y las fechas en catalán', async () => {
    mockFees()

    await renderWithProviders(<MyFeesPage />, { language: 'ca' })

    const table = await screen.findByRole('table')
    const rows = within(table).getAllByRole('row')

    expect(within(rows[1]).getByText(money(10.5, 'ca'))).toBeInTheDocument()
    expect(within(rows[1]).getByText(formatDate('2026-03-31', 'ca'))).toBeInTheDocument()
    expect(within(rows[1]).getByText(formatPeriod('2026-03-01', '2026-03-31', 'ca'))).toBeInTheDocument()
  })

  it('muestra el estado vacío cuando no hay cuotas', async () => {
    mockFees('empty')

    await renderWithProviders(<MyFeesPage />)

    expect(
      await screen.findByText(i18n.t('MyFees_Empty', { ns: 'fees' })),
    ).toBeInTheDocument()
    expect(screen.getByRole('link', { name: i18n.t('Action_Back', { ns: 'fees' }) })).toHaveAttribute(
      'href',
      '/',
    )
  })

  it('traduce el error de la API y vuelve a pedir las cuotas al reintentar', async () => {
    const fetchMock = mockFees('error', 'ok')
    const user = userEvent.setup()

    await renderWithProviders(<MyFeesPage />)

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }))

    expect((await screen.findAllByText('Cuota de marzo de 2026')).length).toBeGreaterThan(0)
    expect(requestsTo(fetchMock, '/api/v1/me/fees')).toHaveLength(2)
  })

  it('enlaza el recibo de la cuota pagada junto a su fila', async () => {
    mockFees()

    await renderWithProviders(<MyFeesPage />)

    const table = await screen.findByRole('table')
    expect(within(table).getByText(/2026-0007/)).toBeInTheDocument()
    const link = within(table).getByRole('link', {
      name: i18n.t('Receipt_Download', { ns: 'fees' }),
    })
    expect(link).toHaveAttribute('href', '/api/v1/receipts/11/pdf')
    expect(link).toHaveAttribute('download')
  })
})
