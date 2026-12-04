import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { MovementsPage } from '@/features/banking/MovementsPage'
import { formatDate } from '@/features/banking/format'
import {
  inventedMovementList,
  withCsrf,
} from '@/features/banking/testFixtures'
import type { BankMovementList } from '@/features/banking/types'
import { renderWithProviders } from '@/test/render'
import { installFetch, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'banking', ...options })
}

function mockMovementsApi(options?: { list?: BankMovementList; error?: boolean }) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname
      if (path === '/api/v1/bank-movements') {
        if (options?.error) {
          return problemResponse(500, 'internal.error')
        }

        return jsonResponse(options?.list ?? inventedMovementList)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

describe('MovementsPage', () => {
  it('pinta los movimientos, sus estados y los totales', async () => {
    mockMovementsApi()

    await renderWithProviders(<MovementsPage />, { route: '/banking' })

    expect((await screen.findAllByText('Júlia F.')).length).toBeGreaterThan(0)
    expect((screen.getAllByText('Mantenimiento')).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Totals_Incomes'))).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Totals_Expenses'))).length).toBeGreaterThan(0)
    expect(screen.getByText(t('Totals_Balance'))).toBeInTheDocument()
  })

  it('no ofrece ningún botón para borrar movimientos', async () => {
    mockMovementsApi()

    await renderWithProviders(<MovementsPage />, { route: '/banking' })

    await screen.findAllByText('Júlia F.')
    expect(screen.queryByRole('button', { name: /borrar|eliminar/i })).not.toBeInTheDocument()
  })

  it('enlaza Revisar y Clasificar con rutas internas de React', async () => {
    const movement = inventedMovementList.rows[0]
    mockMovementsApi({
      list: {
        ...inventedMovementList,
        rows: [
          { ...movement, id: 901, status: 'Unreviewed', amount: 30, memberId: null },
          { ...movement, id: 902, status: 'NotAFee', amount: 15, memberId: null },
        ],
      },
    })

    await renderWithProviders(<MovementsPage />, { route: '/banking' })

    const review = await screen.findAllByRole('link', { name: t('Action_Review') })
    expect(review[0]).toHaveAttribute('href', '/banking/reconcile?accountId=1')

    const classify = screen.getAllByRole('link', { name: t('Reconcile_LinkClassify') })
    expect(classify[0]).toHaveAttribute('href', '/ledger/classify?accountId=1')
  })

  it('muestra el estado vacío', async () => {
    mockMovementsApi({
      list: { ...inventedMovementList, rows: [], totalCount: 0, pageCount: 1 },
    })

    await renderWithProviders(<MovementsPage />, { route: '/banking' })

    expect(await screen.findByText(t('Movements_Empty'))).toBeInTheDocument()
  })

  it('avisa cuando todavía no hay cuentas', async () => {
    mockMovementsApi({
      list: { ...inventedMovementList, accounts: [], rows: [], accountId: null },
    })

    await renderWithProviders(<MovementsPage />, { route: '/banking' })

    expect(await screen.findByText(t('Movements_NoAccounts'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockMovementsApi({ error: true })

    await renderWithProviders(<MovementsPage />, { route: '/banking' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('filtra por tipo y pide la lista con el parámetro correcto', async () => {
    const fetchMock = mockMovementsApi()
    const user = userEvent.setup()

    await renderWithProviders(<MovementsPage />, { route: '/banking' })

    await screen.findAllByText('Júlia F.')
    await user.selectOptions(screen.getByLabelText(t('Filter_Kind')), 'Income')
    await user.click(screen.getByRole('button', { name: t('Action_Filter') }))

    await waitFor(() => {
      const requests = requestsTo(fetchMock, '/api/v1/bank-movements')
      const last = requests[requests.length - 1]
      expect(new URL(last.url).searchParams.get('kind')).toBe('Income')
    })
  })

  it('pagina los resultados', async () => {
    const fetchMock = mockMovementsApi()
    const user = userEvent.setup()

    await renderWithProviders(<MovementsPage />, { route: '/banking' })

    await screen.findAllByText('Júlia F.')
    const pager = screen.getByText(t('Paging_Page', { p0: 1, p1: 2 })).closest('nav')
    expect(pager).not.toBeNull()

    await user.click(within(pager as HTMLElement).getByRole('button', { name: t('Action_Next') }))

    await waitFor(() => {
      const requests = requestsTo(fetchMock, '/api/v1/bank-movements')
      const last = requests[requests.length - 1]
      expect(new URL(last.url).searchParams.get('page')).toBe('2')
    })
  })

  it('muestra la fecha valor solo cuando difiere de la fecha', async () => {
    mockMovementsApi()

    await renderWithProviders(<MovementsPage />, { route: '/banking' })

    await screen.findAllByText('Júlia F.')
    const valueDate = t('Column_ValueDate_Inline', {
      p0: formatDate('2026-10-05', 'es'),
    })
    expect(screen.getAllByText(valueDate).length).toBeGreaterThan(0)
    expect(
      screen.queryByText(
        t('Column_ValueDate_Inline', { p0: formatDate('2026-10-02', 'es') }),
      ),
    ).not.toBeInTheDocument()
  })

  it('pinta los textos del banco como texto, sin interpretar HTML', async () => {
    const movement = inventedMovementList.rows[0]
    mockMovementsApi({
      list: {
        ...inventedMovementList,
        rows: [
          {
            ...movement,
            id: 903,
            movement: "<script>alert('moviment')</script> & socios",
            details: "\"><img src=x onerror=alert('dades')>",
          },
        ],
      },
    })

    const { container } = await renderWithProviders(<MovementsPage />, { route: '/banking' })

    expect(
      (await screen.findAllByText("<script>alert('moviment')</script> & socios")).length,
    ).toBeGreaterThan(0)
    expect(
      screen.getAllByText("\"><img src=x onerror=alert('dades')>").length,
    ).toBeGreaterThan(0)
    expect(container.querySelector('script')).toBeNull()
    expect(container.querySelector('img')).toBeNull()
  })
})
