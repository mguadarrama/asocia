import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { FeesHomePage } from '@/features/fees/admin/FeesHomePage'
import { installFeesApi } from '@/features/fees/admin/testUtils'
import { renderWithProviders } from '@/test/render'
import { jsonResponse, problemResponse } from '@/test/fetch'
import type { Role } from '@/api/me'

function mockHome(roles: Role[] = ['Treasurer']) {
  return installFeesApi(async (request) => {
    const url = new URL(request.url)

    if (
      url.pathname === '/api/v1/fee-charges/emit-pending-receipts' &&
      request.method === 'POST'
    ) {
      return jsonResponse({ emitted: 3 })
    }

    return problemResponse(404, 'not_found')
  }, roles)
}

describe('FeesHomePage', () => {
  it('enlaza con los tipos de cuota y con quién debe qué', async () => {
    mockHome()
    await renderWithProviders(<FeesHomePage />, { route: '/fees' })

    expect(
      screen.getByRole('heading', { name: i18n.t('Fees_Title', { ns: 'fees' }) }),
    ).toBeInTheDocument()

    const types = screen.getAllByRole('link', {
      name: i18n.t('Action_Details', { ns: 'fees' }),
    })
    expect(types[0]).toHaveAttribute('href', '/fees/types')
    expect(types[1]).toHaveAttribute('href', '/fees/charges')

    expect(
      screen.getByRole('link', { name: i18n.t('Fees_Types_Link', { ns: 'fees' }) }),
    ).toHaveAttribute('href', '/fees/types')
    expect(
      screen.getByRole('link', { name: i18n.t('Fees_Debts_Link', { ns: 'fees' }) }),
    ).toHaveAttribute('href', '/fees/charges')
  })

  it('emite los recibos pendientes y enseña cuántos han salido', async () => {
    const { requests } = mockHome()
    const user = userEvent.setup()

    await renderWithProviders(<FeesHomePage />, { route: '/fees' })

    await user.click(
      await screen.findByRole('button', {
        name: i18n.t('Receipt_EmitPending', { ns: 'fees' }),
      }),
    )

    expect(
      await screen.findByText(
        i18n.t('Receipt_EmitPending_Done', { ns: 'fees', p0: 3 }),
      ),
    ).toBeInTheDocument()
    expect(
      requests.some(
        (request) =>
          request.path === '/api/v1/fee-charges/emit-pending-receipts' &&
          request.method === 'POST',
      ),
    ).toBe(true)
  })

  it('sin permiso de tesorería no enseña la emisión de recibos', async () => {
    mockHome(['Secretary'])

    await renderWithProviders(<FeesHomePage />, { route: '/fees' })

    expect(
      await screen.findByRole('heading', { name: i18n.t('Fees_Title', { ns: 'fees' }) }),
    ).toBeInTheDocument()
    expect(
      screen.queryByRole('button', {
        name: i18n.t('Receipt_EmitPending', { ns: 'fees' }),
      }),
    ).not.toBeInTheDocument()
  })
})
