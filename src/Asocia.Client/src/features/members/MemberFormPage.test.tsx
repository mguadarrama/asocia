import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router'

import { i18n } from '@/i18n'
import { MemberFormPage } from '@/features/members/MemberFormPage'
import {
  inventedMember,
  meWithRoles,
  validationResponse,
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

function formPage() {
  return (
    <Routes>
      <Route path="/members/new" element={<MemberFormPage mode="create" />} />
      <Route path="/members/:id/edit" element={<MemberFormPage mode="edit" />} />
      <Route path="*" element={<div />} />
    </Routes>
  )
}

function mockFormApi(options?: { createError?: Response; updateError?: Response }) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/me') {
        return jsonResponse(meWithRoles(['Secretary']))
      }

      if (path === '/api/v1/members/new') {
        return jsonResponse({
          nextMemberNumber: 12,
          today: '2026-12-03',
          monthlyFeeTypes: [{ id: 3, name: 'Quota mensual' }],
        })
      }

      if (path === '/api/v1/members/7/edit-form') {
        return jsonResponse({
          member: inventedMember,
          canEditEmail: false,
          today: '2026-12-03',
          monthlyFeeTypes: [{ id: 3, name: 'Quota mensual' }],
        })
      }

      if (path === '/api/v1/members' && request.method === 'POST') {
        return options?.createError ?? jsonResponse(inventedMember, 201)
      }

      if (path === '/api/v1/members/7' && request.method === 'PUT') {
        return options?.updateError ?? jsonResponse(inventedMember)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

async function fillRequiredFields(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByLabelText(t('Field_FirstName')), 'Júlia')
  await user.type(screen.getByLabelText(t('Field_LastName')), 'Ferrer Casals')
  await user.type(screen.getByLabelText(t('Field_Email')), 'socia1@example.org')
}

describe('MemberFormPage', () => {
  it('crea un socio con los valores del formulario', async () => {
    const fetchMock = mockFormApi()
    const user = userEvent.setup()

    await renderWithProviders(formPage(), { route: '/members/new' })

    await screen.findByDisplayValue('12')
    await fillRequiredFields(user)
    await user.click(screen.getByRole('button', { name: t('Action_Save') }))

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/members').filter(
          (request) => request.method === 'POST',
        ),
      ).toHaveLength(1)
    })

    const [request] = requestsTo(fetchMock, '/api/v1/members').filter(
      (item) => item.method === 'POST',
    )
    expect(await request.json()).toEqual({
      memberNumber: 12,
      firstName: 'Júlia',
      lastName: 'Ferrer Casals',
      email: 'socia1@example.org',
      phone: null,
      nationalId: null,
      alias: null,
      coHolderName: null,
      joinedOn: '2026-12-03',
      recurringFeeTypeId: null,
      recurringFeeAmount: null,
      sendInvitation: true,
    })
  })

  it('muestra los errores por campo que devuelve la API', async () => {
    mockFormApi({
      createError: validationResponse({
        email: ['email_taken'],
        memberNumber: ['number_taken'],
      }),
    })
    const user = userEvent.setup()

    await renderWithProviders(formPage(), { route: '/members/new' })

    await screen.findByDisplayValue('12')
    await fillRequiredFields(user)
    await user.click(screen.getByRole('button', { name: t('Action_Save') }))

    expect(
      await screen.findByText(
        i18n.t('errors.validation.email_taken', { ns: 'common' }),
      ),
    ).toBeInTheDocument()
    expect(
      screen.getByText(i18n.t('errors.validation.number_taken', { ns: 'common' })),
    ).toBeInTheDocument()
  })

  it('en el alta no envía un importe que no es un número', async () => {
    const fetchMock = mockFormApi()
    const user = userEvent.setup()

    await renderWithProviders(formPage(), { route: '/members/new' })

    await screen.findByDisplayValue('12')
    await fillRequiredFields(user)
    await user.type(screen.getByLabelText(t('Field_RecurringFeeAmount')), 'abc')
    await user.click(screen.getByRole('button', { name: t('Action_Save') }))

    expect(await screen.findByText(t('Val_RecurringFeeAmountInvalid'))).toBeInTheDocument()
    expect(
      requestsTo(fetchMock, '/api/v1/members').filter(
        (request) => request.method === 'POST',
      ),
    ).toHaveLength(0)
  })

  it('edita con el email de solo lectura y envía el PUT', async () => {
    const fetchMock = mockFormApi()
    const user = userEvent.setup()

    await renderWithProviders(formPage(), { route: '/members/7/edit' })

    const email = await screen.findByDisplayValue('socia1@example.org')
    expect(email).toHaveAttribute('readonly')
    expect(screen.getByText(t('Help_EmailRequiresAdmin'))).toBeInTheDocument()

    const phone = screen.getByLabelText(t('Field_Phone'))
    await user.clear(phone)
    await user.type(phone, '600333444')
    await user.click(screen.getByRole('button', { name: t('Action_Save') }))

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/members/7').filter(
          (request) => request.method === 'PUT',
        ),
      ).toHaveLength(1)
    })

    const [request] = requestsTo(fetchMock, '/api/v1/members/7').filter(
      (item) => item.method === 'PUT',
    )
    expect(await request.json()).toEqual({
      memberNumber: 12,
      firstName: 'Júlia',
      lastName: 'Ferrer Casals',
      email: 'socia1@example.org',
      phone: '600333444',
      nationalId: '00000001R',
      alias: 'Júlia F.',
      coHolderName: null,
      joinedOn: '2025-01-15',
      recurringFeeTypeId: 3,
      recurringFeeAmount: 12.5,
      sendInvitation: false,
    })
  })
})
