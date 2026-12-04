import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { MembersListPage } from '@/features/members/MembersListPage'
import { formatAmount } from '@/features/members/format'
import {
  csvResponse,
  inventedList,
  meWithRoles,
  withCsrf,
} from '@/features/members/testFixtures'
import { renderWithProviders } from '@/test/render'
import {
  installFetch,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'members', ...options })
}

/** Intl mete un espacio duro antes del euro: Testing Library normaliza. */
function normalizeMoney(value: string): string {
  return value.replace(/\u00a0/g, ' ')
}

function mockMembersApi(options?: {
  list?: unknown
  listError?: boolean
  status?: string
  capital?: unknown
}) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/me') {
        return jsonResponse(meWithRoles(['Secretary']))
      }

      if (path === '/api/v1/capital') {
        return jsonResponse(options?.capital ?? { items: [], total: 0 })
      }

      if (path === '/api/v1/members' && request.method === 'GET') {
        if (options?.listError) {
          return problemResponse(500, 'internal.error')
        }

        return jsonResponse(
          options?.list ?? { ...inventedList, status: options?.status ?? 'active' },
        )
      }

      if (path === '/api/v1/members/invitations') {
        return jsonResponse({ sent: 2 })
      }

      if (path === '/api/v1/members/export') {
        return csvResponse('socios.csv')
      }

      if (path === '/api/v1/members/import-sample') {
        return csvResponse('socios-ejemplo.csv')
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

describe('MembersListPage', () => {
  it('pinta los socios de la respuesta simulada', async () => {
    mockMembersApi()

    await renderWithProviders(<MembersListPage />, { route: '/members' })

    expect(await screen.findByText('Júlia Ferrer Casals')).toBeInTheDocument()
    expect(screen.getByText('Pau Vidal Rius')).toBeInTheDocument()
    expect(screen.getByText('socia1@example.org')).toBeInTheDocument()
    expect(screen.getByText(t('List_Showing', { p0: 2, p1: 2 }))).toBeInTheDocument()
  })

  it('muestra el estado vacío', async () => {
    mockMembersApi({
      list: { ...inventedList, items: [], totalCount: 0, totalPages: 0 },
    })

    await renderWithProviders(<MembersListPage />, { route: '/members' })

    expect(await screen.findByText(t('List_Empty'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockMembersApi({ listError: true })

    await renderWithProviders(<MembersListPage />, { route: '/members' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: t('Action_Retry') }),
    ).toBeInTheDocument()
  })

  it('avisa de los datos personales antes de exportar y espera confirmación', async () => {
    const fetchMock = mockMembersApi()
    const user = userEvent.setup()

    await renderWithProviders(<MembersListPage />, {
      route: '/members?search=J%C3%BAlia&status=left',
    })

    await user.click(await screen.findByRole('button', { name: t('Action_Export') }))

    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText(t('Export_Warning'))).toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/members/export')).toHaveLength(0)

    await user.click(
      within(dialog).getByRole('button', { name: t('Export_Confirm') }),
    )

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/members/export')).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/members/export')[0]
    const url = new URL(request.url)
    expect(url.searchParams.get('search')).toBe('Júlia')
    expect(url.searchParams.get('status')).toBe('left')
  })

  it('descarga el CSV de ejemplo', async () => {
    const fetchMock = mockMembersApi()
    const user = userEvent.setup()

    await renderWithProviders(<MembersListPage />, { route: '/members' })

    await user.click(
      await screen.findByRole('button', { name: t('Action_DownloadSample') }),
    )

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/members/import-sample')).toHaveLength(1)
    })
  })

  it('invita a los que no han entrado nunca solo tras confirmar', async () => {
    const fetchMock = mockMembersApi({
      list: { ...inventedList, status: 'never', totalCount: 2 },
    })
    const user = userEvent.setup()

    await renderWithProviders(<MembersListPage />, {
      route: '/members?status=never',
    })

    await user.click(await screen.findByRole('button', { name: t('InviteAll') }))

    const dialog = await screen.findByRole('dialog')
    expect(
      within(dialog).getByText(t('InviteAll_Confirm', { p0: 2 })),
    ).toBeInTheDocument()

    await user.click(
      within(dialog).getByRole('button', { name: t('InviteAll') }),
    )

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/members/invitations')).toHaveLength(1)
    })

    expect(
      await screen.findByText(t('InviteAll_Result', { p0: 2 })),
    ).toBeInTheDocument()
  })

  it('cambia el filtro de estado y vuelve a pedir la lista', async () => {
    const fetchMock = mockMembersApi()
    const user = userEvent.setup()

    await renderWithProviders(<MembersListPage />, { route: '/members' })

    await screen.findByText('Júlia Ferrer Casals')
    await user.click(screen.getByRole('button', { name: t('Filter_Left') }))

    await waitFor(() => {
      const requests = requestsTo(fetchMock, '/api/v1/members')
      const last = requests[requests.length - 1]
      expect(new URL(last.url).searchParams.get('status')).toBe('left')
    })
  })

  it('enseña la columna de capital social solo en una cooperativa', async () => {
    mockMembersApi({
      list: { ...inventedList, capitalEnabled: true },
      capital: {
        items: [
          { memberId: 7, memberNumber: 12, fullName: 'Júlia Ferrer Casals', balance: 300 },
          { memberId: 8, memberNumber: 13, fullName: 'Pau Vidal Rius', balance: 50 },
        ],
        total: 350,
      },
    })

    await renderWithProviders(<MembersListPage />, { route: '/members' })

    expect(
      await screen.findByRole('columnheader', { name: t('Column_Capital') }),
    ).toBeInTheDocument()

    const table = screen.getByRole('table')
    expect(
      within(table).getByText(normalizeMoney(formatAmount(300, i18n.language))),
    ).toBeInTheDocument()
    expect(
      within(table).getByText(normalizeMoney(formatAmount(50, i18n.language))),
    ).toBeInTheDocument()
  })

  it('no pide el capital ni enseña la columna en una asociación', async () => {
    const fetchMock = mockMembersApi()

    await renderWithProviders(<MembersListPage />, { route: '/members' })

    await screen.findByText('Júlia Ferrer Casals')
    expect(
      screen.queryByRole('columnheader', { name: t('Column_Capital') }),
    ).not.toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/capital')).toHaveLength(0)
  })
})
