import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router'

import { i18n } from '@/i18n'
import { ChargeCreatePage } from '@/features/fees/admin/ChargeCreatePage'
import {
  installFeesApi,
  validationProblem,
} from '@/features/fees/admin/testUtils'
import { todayIso } from '@/features/fees/admin/format'
import { renderWithProviders } from '@/test/render'
import { jsonResponse, problemResponse } from '@/test/fetch'

const createForm = {
  members: [
    { id: 3, memberNumber: 11, fullName: 'Marta Puig' },
    { id: 4, memberNumber: null, fullName: 'Jordi Sala' },
  ],
  feeTypes: [
    { id: 5, name: 'Cuota de entrada', kind: 'Entry' as const, period: 'None' as const, defaultAmount: 30 },
  ],
}

function renderPage() {
  return renderWithProviders(
    <Routes>
      <Route path="/fees/charges/new" element={<ChargeCreatePage />} />
      <Route path="/fees/charges/:id" element={<div>charge-details</div>} />
    </Routes>,
    { route: '/fees/charges/new' },
  )
}

function mockCreate(options: {
  answer?: 'ok' | 'empty' | 'error'
  serverError?: Response
} = {}) {
  return installFeesApi(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === '/api/v1/fee-charges/create-form') {
      if (options.answer === 'error') {
        return problemResponse(500, 'internal.error')
      }
      return jsonResponse(
        options.answer === 'empty' ? { members: [], feeTypes: [] } : createForm,
      )
    }

    if (url.pathname === '/api/v1/fee-charges' && request.method === 'POST') {
      return options.serverError ?? jsonResponse({ id: 99 }, 201)
    }

    return problemResponse(404, 'not_found')
  })
}

describe('ChargeCreatePage', () => {
  it('crea la cuota con el socio, el tipo, el importe y el concepto', async () => {
    const { requests } = mockCreate()
    const user = userEvent.setup()

    await renderPage()

    await user.selectOptions(
      await screen.findByLabelText(i18n.t('Field_Member', { ns: 'fees' })),
      '3',
    )
    await user.selectOptions(screen.getByLabelText(i18n.t('Field_FeeType', { ns: 'fees' })), '5')
    await user.type(screen.getByLabelText(i18n.t('Field_ChargeAmount', { ns: 'fees' })), '30')
    await user.type(
      screen.getByLabelText(i18n.t('Field_Concept', { ns: 'fees' })),
      'Cuota de entrada',
    )
    await user.click(screen.getByRole('button', { name: i18n.t('Action_Save', { ns: 'fees' }) }))

    expect(await screen.findByText('charge-details')).toBeInTheDocument()

    const created = requests.find(
      (request) => request.path === '/api/v1/fee-charges' && request.method === 'POST',
    )
    expect(created?.body).toEqual({
      memberId: 3,
      feeTypeId: 5,
      amount: 30,
      dueDate: todayIso(),
      concept: 'Cuota de entrada',
    })
  })

  it('muestra el vacío cuando no hay socios o tipos que asignar', async () => {
    mockCreate({ answer: 'empty' })

    await renderPage()

    expect(
      await screen.findByText(i18n.t('Charges_Create_Empty', { ns: 'fees' })),
    ).toBeInTheDocument()
  })

  it('traduce el error de la API al cargar el formulario y reintenta', async () => {
    mockCreate({ answer: 'error' })

    await renderPage()

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('enseña el error por campo que devuelve la API', async () => {
    mockCreate({ serverError: validationProblem({ concept: ['max_length'] }) })
    const user = userEvent.setup()

    await renderPage()

    await user.selectOptions(
      await screen.findByLabelText(i18n.t('Field_Member', { ns: 'fees' })),
      '3',
    )
    await user.selectOptions(screen.getByLabelText(i18n.t('Field_FeeType', { ns: 'fees' })), '5')
    await user.type(screen.getByLabelText(i18n.t('Field_ChargeAmount', { ns: 'fees' })), '30')
    await user.type(screen.getByLabelText(i18n.t('Field_Concept', { ns: 'fees' })), 'Entrada')
    await user.click(screen.getByRole('button', { name: i18n.t('Action_Save', { ns: 'fees' }) }))

    await waitFor(() =>
      expect(
        screen.getByText(i18n.t('errors.validation.max_length', { ns: 'common' })),
      ).toBeInTheDocument(),
    )
  })
})
