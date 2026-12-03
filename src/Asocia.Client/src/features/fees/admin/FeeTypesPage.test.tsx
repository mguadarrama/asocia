import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { FeeTypesPage } from '@/features/fees/admin/FeeTypesPage'
import {
  inventedFeeTypes,
  installFeesApi,
  money,
} from '@/features/fees/admin/testUtils'
import { renderWithProviders } from '@/test/render'
import { emptyResponse, jsonResponse, problemResponse } from '@/test/fetch'

function mockTypes(
  answer: 'ok' | 'empty' | 'error' = 'ok',
  next: 'ok' | 'empty' = 'ok',
) {
  let calls = 0
  return installFeesApi(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === '/api/v1/fee-types' && request.method === 'GET') {
      calls += 1
      const current = calls === 1 ? answer : next
      if (current === 'error') {
        return problemResponse(500, 'internal.error')
      }
      return jsonResponse({
        items: current === 'empty' ? [] : inventedFeeTypes,
        activeMembersWithoutFee: 2,
      })
    }

    if (url.pathname === '/api/v1/fee-types/1/toggle-active') {
      return emptyResponse()
    }
    if (url.pathname === '/api/v1/fee-types/2' && request.method === 'DELETE') {
      return emptyResponse()
    }
    if (url.pathname === '/api/v1/fee-types/1/assign-to-active-members') {
      return jsonResponse({ assigned: 2, feeTypeName: 'Cuota mensual' })
    }

    return problemResponse(404, 'not_found')
  })
}

describe('FeeTypesPage', () => {
  it('pinta los tipos con su importe y su estado', async () => {
    mockTypes()

    await renderWithProviders(<FeeTypesPage />, { route: '/fees/types' })

    const table = await screen.findByRole('table')
    const rows = within(table).getAllByRole('row')
    expect(rows).toHaveLength(4)

    expect(within(rows[1]).getByText(inventedFeeTypes[0].name)).toBeInTheDocument()
    expect(within(rows[1]).getByText('Mensual')).toBeInTheDocument()
    expect(within(rows[1]).getByText(money(15, 'es'))).toBeInTheDocument()
    expect(within(rows[1]).getByText('Activo')).toBeInTheDocument()

    expect(within(rows[2]).getByText('Anual')).toBeInTheDocument()
    expect(within(rows[2]).getByText('Inactivo')).toBeInTheDocument()
  })

  it('muestra el estado vacío de los tipos activos', async () => {
    mockTypes('empty')

    await renderWithProviders(<FeeTypesPage />, { route: '/fees/types' })

    expect(
      await screen.findByText(i18n.t('Types_Empty_Active', { ns: 'fees' })),
    ).toBeInTheDocument()
    const createLinks = screen.getAllByRole('link', {
      name: i18n.t('Action_Create', { ns: 'fees' }),
    })
    expect(createLinks[0]).toHaveAttribute('href', '/fees/types/new')
  })

  it('traduce el error de la API y vuelve a pedir los tipos', async () => {
    const { requests } = mockTypes('error', 'ok')
    const user = userEvent.setup()

    await renderWithProviders(<FeeTypesPage />, { route: '/fees/types' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }))

    expect(await screen.findByRole('table')).toBeInTheDocument()
    expect(
      requests.filter((request) => request.path === '/api/v1/fee-types' && request.method === 'GET'),
    ).toHaveLength(2)
  })

  it('activa y desactiva con el endpoint del tipo', async () => {
    const { requests } = mockTypes()
    const user = userEvent.setup()

    await renderWithProviders(<FeeTypesPage />, { route: '/fees/types' })

    const table = await screen.findByRole('table')
    const row = within(table).getByText('Cuota mensual').closest('tr')
    expect(row).not.toBeNull()

    await user.click(within(row as HTMLElement).getByRole('button', { name: 'Desactivar' }))

    await waitFor(() =>
      expect(
        requests.some(
          (request) =>
            request.path === '/api/v1/fee-types/1/toggle-active' && request.method === 'POST',
        ),
      ).toBe(true),
    )
  })

  it('borra un tipo después de confirmarlo', async () => {
    const { requests } = mockTypes()
    const user = userEvent.setup()

    await renderWithProviders(<FeeTypesPage />, { route: '/fees/types' })

    const table = await screen.findByRole('table')
    const row = within(table).getByText('Cuota anual').closest('tr')
    await user.click(within(row as HTMLElement).getByRole('button', { name: 'Borrar' }))

    const dialog = await screen.findByRole('dialog')
    expect(
      within(dialog).getByText(i18n.t('Confirm_Delete', { ns: 'fees' })),
    ).toBeInTheDocument()

    await user.click(within(dialog).getByRole('button', { name: 'Borrar' }))

    await waitFor(() =>
      expect(
        requests.some(
          (request) => request.path === '/api/v1/fee-types/2' && request.method === 'DELETE',
        ),
      ).toBe(true),
    )
  })

  it('asigna el tipo mensual a los socios activos y avisa del resultado', async () => {
    const { requests } = mockTypes()
    const user = userEvent.setup()

    await renderWithProviders(<FeeTypesPage />, { route: '/fees/types' })

    const table = await screen.findByRole('table')
    const row = within(table).getByText('Cuota mensual').closest('tr')
    const assign = i18n.t('Action_AssignMonthly', { ns: 'fees' })
    await user.click(within(row as HTMLElement).getByRole('button', { name: assign }))

    const dialog = await screen.findByRole('dialog')
    expect(
      within(dialog).getByText(i18n.t('Types_Assign_Confirm', { ns: 'fees', p0: 2 })),
    ).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: assign }))

    expect(
      await screen.findByText(
        i18n.t('Types_Assign_Done', { ns: 'fees', p0: 2, p1: 'Cuota mensual' }),
      ),
    ).toBeInTheDocument()
    expect(
      requests.some(
        (request) =>
          request.path === '/api/v1/fee-types/1/assign-to-active-members' &&
          request.method === 'POST',
      ),
    ).toBe(true)
  })

  it('pide todos los tipos, incluidos los inactivos', async () => {
    const { requests } = mockTypes()
    const user = userEvent.setup()

    await renderWithProviders(<FeeTypesPage />, { route: '/fees/types' })
    await screen.findByRole('table')

    await user.selectOptions(
      screen.getByLabelText(i18n.t('Types_Filter_Show', { ns: 'fees' })),
      'all',
    )

    await waitFor(() =>
      expect(
        requests.some(
          (request) => request.path === '/api/v1/fee-types' && request.search === '?show=all',
        ),
      ).toBe(true),
    )
  })
})
