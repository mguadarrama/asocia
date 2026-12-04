import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import type { HomeSummary } from '@/features/home/api'
import { HomePage } from '@/features/home/HomePage'
import { renderWithProviders } from '@/test/render'
import { installFetch, inventedMe, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

const EMPTY: HomeSummary = {
  member: null,
  treasury: null,
  secretary: null,
  accounts: null,
  admin: null,
}

const MEMBER: HomeSummary = {
  ...EMPTY,
  member: { pendingCount: 2, pendingAmount: 25.5 },
}

const TREASURY: HomeSummary = {
  ...MEMBER,
  treasury: {
    incomesToReview: 3,
    unclassifiedMovements: 4,
    overdueCharges: 2,
    overdueAmount: 30,
    lastImportAtUtc: '2027-03-30T08:15:00Z',
  },
}

const SECRETARY: HomeSummary = {
  ...MEMBER,
  secretary: {
    joinedLast30Days: 1,
    leftLast30Days: 2,
    activeWithoutEmail: 3,
    failedInvitations: 4,
    pendingAnonymizations: 5,
  },
}

const ACCOUNTS: HomeSummary = {
  ...MEMBER,
  accounts: { bankBalance: 1000, cashBalance: 50, pendingToCollect: 75.5 },
}

const ADMIN: HomeSummary = {
  ...TREASURY,
  secretary: SECRETARY.secretary,
  accounts: ACCOUNTS.accounts,
  admin: { failedEmails: 1, pendingEmails: 6 },
}

type Answer = 'ok' | 'error'

function mockHome(roles: string[], summary: HomeSummary, answer: Answer = 'ok') {
  let calls = 0
  return installFetch(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/me') {
      return jsonResponse({ ...inventedMe, roles })
    }

    if (path === '/api/v1/home/summary') {
      calls += 1
      if (answer === 'error' && calls === 1) {
        return problemResponse(500, 'internal.error')
      }
      return jsonResponse(summary)
    }

    return problemResponse(404, 'not_found')
  })
}

const t = (key: string, ns = 'common', options?: Record<string, unknown>) =>
  i18n.t(key, { ns, ...options })

describe('HomePage', () => {
  it('saluda y pinta el bloque de cuotas del socio con sus dos enlaces', async () => {
    mockHome([], MEMBER)

    await renderWithProviders(<HomePage />)

    expect(
      await screen.findByText(t('Home_Greeting', 'common', { p0: 'Marta Puig' })),
    ).toBeInTheDocument()
    expect(screen.getByText(t('Home_MyFees_Title'))).toBeInTheDocument()
    expect(screen.getByText(/25,50/)).toBeInTheDocument()
    expect(screen.getByText(t('Home_MyFees_Count', 'common', { count: 2 }))).toBeInTheDocument()

    expect(screen.getByRole('link', { name: t('Home_MyFees_Link') })).toHaveAttribute(
      'href',
      '/my-fees',
    )
    expect(screen.getByRole('link', { name: t('Nav_MyData') })).toHaveAttribute(
      'href',
      '/my-data',
    )
  })

  it('el socio sin rol solo ve su bloque de cuotas', async () => {
    mockHome([], MEMBER)

    await renderWithProviders(<HomePage />)

    await screen.findByText(t('Home_MyFees_Title'))
    expect(screen.queryByText(t('Nav_Group_Treasury'))).not.toBeInTheDocument()
    expect(screen.queryByText(t('Nav_Members', 'members'))).not.toBeInTheDocument()
    expect(screen.queryByText(t('Home_Accounts_Title'))).not.toBeInTheDocument()
    expect(screen.queryByText(t('Outbox_Title', 'email'))).not.toBeInTheDocument()
  })

  it('el tesorero ve la tesorería con Importar y Revisar, sin el bloque de secretaría', async () => {
    mockHome(['Treasurer'], TREASURY)

    await renderWithProviders(<HomePage />)

    expect(await screen.findByText(t('Nav_Group_Treasury'))).toBeInTheDocument()
    expect(screen.getByText(t('Home_Tile_Reconcile'))).toBeInTheDocument()
    expect(screen.getByRole('link', { name: t('Import_Title', 'banking') })).toHaveAttribute(
      'href',
      '/banking/import',
    )
    expect(
      screen.getByRole('link', { name: t('Reconcile_Title', 'banking') }),
    ).toHaveAttribute('href', '/banking/reconcile')

    expect(screen.queryByText(t('Nav_Members', 'members'))).not.toBeInTheDocument()
    expect(screen.queryByText(t('Home_Secretary_Joined'))).not.toBeInTheDocument()
    expect(screen.queryByText(t('Outbox_Title', 'email'))).not.toBeInTheDocument()
  })

  it('el secretario ve socios y el resumen de tesorería, sin operar', async () => {
    mockHome(['Secretary'], { ...SECRETARY, accounts: ACCOUNTS.accounts })

    await renderWithProviders(<HomePage />)

    expect(await screen.findByText(t('Nav_Members', 'members'))).toBeInTheDocument()
    expect(screen.getByText(t('Home_Secretary_Joined'))).toBeInTheDocument()
    expect(screen.getByText(t('Home_Secretary_PendingAnonymizations'))).toBeInTheDocument()
    expect(screen.getByText(t('Home_Accounts_Title'))).toBeInTheDocument()

    expect(screen.queryByText(t('Nav_Group_Treasury'))).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: t('Import_Title', 'banking') })).not.toBeInTheDocument()
  })

  it('el presidente ve las cifras y el Estado de cuentas, sin el bloque de socios', async () => {
    mockHome(['President'], ACCOUNTS)

    await renderWithProviders(<HomePage />)

    expect(await screen.findByText(t('Home_Accounts_Title'))).toBeInTheDocument()
    expect(screen.getByText(/1000,00/)).toBeInTheDocument()
    expect(screen.getByText(/75,50/)).toBeInTheDocument()
    expect(
      screen.getByRole('link', { name: t('Home_Card_Statement') }),
    ).toHaveAttribute('href', '/ledger/statement')

    expect(screen.queryByText(t('Nav_Members', 'members'))).not.toBeInTheDocument()
    expect(screen.queryByText(t('Nav_Group_Treasury'))).not.toBeInTheDocument()
  })

  it('el administrador ve todos los bloques una sola vez', async () => {
    mockHome(['Admin'], ADMIN)

    await renderWithProviders(<HomePage />)

    await screen.findByText(t('Home_MyFees_Title'))
    expect(screen.getAllByText(t('Nav_Group_Treasury'))).toHaveLength(1)
    expect(screen.getAllByText(t('Home_Accounts_Title'))).toHaveLength(1)
    expect(screen.getAllByText(t('Outbox_Title', 'email'))).toHaveLength(1)
    expect(screen.getByText(t('Home_Secretary_Joined'))).toBeInTheDocument()
    expect(
      screen.getByRole('link', { name: t('Menu_Emails', 'email') }),
    ).toHaveAttribute('href', '/settings/email')
  })

  it('si la cuenta técnica no trae bloque de socio, no pinta las cuotas', async () => {
    mockHome(['Admin'], { ...ACCOUNTS, member: null })

    await renderWithProviders(<HomePage />)

    await screen.findByText(t('Home_Accounts_Title'))
    expect(screen.queryByText(t('Home_MyFees_Title'))).not.toBeInTheDocument()
  })

  it('traduce el error de la API y deja reintentar', async () => {
    const fetchMock = mockHome([], MEMBER, 'error')
    const user = userEvent.setup()

    await renderWithProviders(<HomePage />)

    expect(
      await screen.findByText(t('errors.internal.error', 'common')),
    ).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: t('Common_Retry') }))

    expect(
      await screen.findByText(t('Home_MyFees_Count', 'common', { count: 2 })),
    ).toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/home/summary')).toHaveLength(2)
  })
})
