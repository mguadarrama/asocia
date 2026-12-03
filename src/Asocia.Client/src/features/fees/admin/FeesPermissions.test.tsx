import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'
import { Route, Routes } from 'react-router'

import { i18n } from '@/i18n'
import { ChargeDetailsPage } from '@/features/fees/admin/ChargeDetailsPage'
import { FeeChargesPage } from '@/features/fees/admin/FeeChargesPage'
import { FeeTypesPage } from '@/features/fees/admin/FeeTypesPage'
import {
  inventedCharge,
  inventedFeeTypes,
  installFeesApi,
} from '@/features/fees/admin/testUtils'
import { renderWithProviders } from '@/test/render'
import { jsonResponse, problemResponse } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'fees', ...options })
}

function mockCharges() {
  return installFeesApi(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === '/api/v1/fee-charges' && request.method === 'GET') {
      return jsonResponse({
        status: 'open',
        feeTypes: [],
        rows: [inventedCharge()],
        totals: { count: 1, amount: 15, paid: 4.5, pending: 10.5 },
      })
    }

    if (url.pathname === '/api/v1/fee-charges/1' && request.method === 'GET') {
      return jsonResponse(inventedCharge())
    }

    return problemResponse(404, 'not_found')
  }, ['President'])
}

function mockTypes() {
  return installFeesApi(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === '/api/v1/fee-types' && request.method === 'GET') {
      return jsonResponse({ items: inventedFeeTypes, activeMembersWithoutFee: 2 })
    }

    return problemResponse(404, 'not_found')
  }, ['President'])
}

describe('Cuotas en modo consulta (Presidente)', () => {
  it('la lista de cuotas no ofrece generar, crear ni exportar', async () => {
    mockCharges()

    await renderWithProviders(<FeeChargesPage />, { route: '/fees/charges' })

    await screen.findByRole('table')
    expect(screen.getByText('Marta Puig (11)')).toBeInTheDocument()

    expect(screen.queryByRole('link', { name: t('Action_Generate') })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: t('Action_CreateSingle') })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: t('Action_Export') })).not.toBeInTheDocument()
  })

  it('los tipos de cuota no ofrecen crear, editar, asignar, activar ni borrar', async () => {
    mockTypes()

    await renderWithProviders(<FeeTypesPage />, { route: '/fees/types' })

    await screen.findByRole('table')

    expect(screen.queryByRole('link', { name: t('Action_Create') })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: t('Action_Edit') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_AssignMonthly') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Deactivate') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Delete') })).not.toBeInTheDocument()
  })

  it('la ficha de una cuota no ofrece cobrar ni anular', async () => {
    mockCharges()

    await renderWithProviders(
      <Routes>
        <Route path="/fees/charges/:id" element={<ChargeDetailsPage />} />
      </Routes>,
      { route: '/fees/charges/1' },
    )

    await screen.findByRole('heading', { name: t('Details_Title') })

    expect(
      screen.queryByRole('link', { name: t('Action_RecordPayment') }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: t('Action_CancelCharge') }),
    ).not.toBeInTheDocument()
  })
})
