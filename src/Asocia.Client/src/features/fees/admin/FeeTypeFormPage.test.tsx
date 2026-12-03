import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router'

import { i18n } from '@/i18n'
import { FeeTypeFormPage } from '@/features/fees/admin/FeeTypeFormPage'
import {
  inventedFeeType,
  installFeesApi,
  validationProblem,
} from '@/features/fees/admin/testUtils'
import { renderWithProviders } from '@/test/render'
import { jsonResponse, problemResponse } from '@/test/fetch'

function renderForm(route: string) {
  return renderWithProviders(
    <Routes>
      <Route path="/fees/types/new" element={<FeeTypeFormPage />} />
      <Route path="/fees/types/:id/edit" element={<FeeTypeFormPage />} />
      <Route path="/fees/types" element={<div>types-list</div>} />
    </Routes>,
    { route },
  )
}

function mockForm(options: { answer?: 'ok' | 'error'; serverError?: Response } = {}) {
  return installFeesApi(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === '/api/v1/fee-types/1' && request.method === 'GET') {
      return options.answer === 'error'
        ? problemResponse(500, 'internal.error')
        : jsonResponse(inventedFeeType)
    }

    if (url.pathname === '/api/v1/fee-types' && request.method === 'POST') {
      return options.serverError ?? jsonResponse({ ...inventedFeeType }, 201)
    }

    if (url.pathname === '/api/v1/fee-types/1' && request.method === 'PUT') {
      return options.serverError ?? jsonResponse({ ...inventedFeeType })
    }

    return problemResponse(404, 'not_found')
  })
}

describe('FeeTypeFormPage', () => {
  it('empieza vacío y crea el tipo con el cuerpo que espera la API', async () => {
    const { requests } = mockForm()
    const user = userEvent.setup()

    await renderForm('/fees/types/new')

    const name = screen.getByLabelText(i18n.t('Field_Name', { ns: 'fees' }))
    const amount = screen.getByLabelText(i18n.t('Field_Amount', { ns: 'fees' }))
    expect(name).toHaveValue('')
    expect(amount).toHaveValue('')

    await user.type(name, 'Cuota mensual')
    await user.type(amount, '12,50')
    await user.click(screen.getByRole('button', { name: i18n.t('Action_Save', { ns: 'fees' }) }))

    expect(await screen.findByText('types-list')).toBeInTheDocument()

    const created = requests.find(
      (request) => request.path === '/api/v1/fee-types' && request.method === 'POST',
    )
    expect(created?.body).toEqual({
      name: 'Cuota mensual',
      kind: 'Periodic',
      period: 'Annual',
      defaultAmount: 12.5,
      description: null,
      dueDay: 10,
      earlyPaymentDays: 5,
    })
  })

  it('carga el tipo y lo guarda con PUT en su id', async () => {
    const { requests } = mockForm()
    const user = userEvent.setup()

    await renderForm('/fees/types/1/edit')

    const name = await screen.findByLabelText(i18n.t('Field_Name', { ns: 'fees' }))
    await waitFor(() => expect(name).toHaveValue('Cuota mensual'))
    expect(screen.getByLabelText(i18n.t('Field_Amount', { ns: 'fees' }))).toHaveValue('15,00')
    expect(screen.getByLabelText(i18n.t('Field_DueDay', { ns: 'fees' }))).toHaveValue(10)

    await user.clear(name)
    await user.type(name, 'Cuota mensual 2026')
    await user.click(screen.getByRole('button', { name: i18n.t('Action_Save', { ns: 'fees' }) }))

    expect(await screen.findByText('types-list')).toBeInTheDocument()

    const updated = requests.find(
      (request) => request.path === '/api/v1/fee-types/1' && request.method === 'PUT',
    )
    expect(updated?.body).toEqual({
      name: 'Cuota mensual 2026',
      kind: 'Periodic',
      period: 'Monthly',
      defaultAmount: 15,
      description: 'La cuota de cada mes',
      dueDay: 10,
      earlyPaymentDays: 5,
    })
  })

  it('enseña el error por campo que devuelve la API', async () => {
    mockForm({ serverError: validationProblem({ name: ['max_length'] }) })
    const user = userEvent.setup()

    await renderForm('/fees/types/new')

    await user.type(screen.getByLabelText(i18n.t('Field_Name', { ns: 'fees' })), 'Cuota')
    await user.type(screen.getByLabelText(i18n.t('Field_Amount', { ns: 'fees' })), '10')
    await user.click(screen.getByRole('button', { name: i18n.t('Action_Save', { ns: 'fees' }) }))

    expect(
      await screen.findByText(i18n.t('errors.validation.max_length', { ns: 'common' })),
    ).toBeInTheDocument()
  })

  it('traduce el error de la API al cargar la ficha', async () => {
    mockForm({ answer: 'error' })

    await renderForm('/fees/types/1/edit')

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })
})
