import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router'

import { i18n } from '@/i18n'
import { MemberDetailsPage } from '@/features/members/MemberDetailsPage'
import { MembersListPage } from '@/features/members/MembersListPage'
import {
  inventedDetails,
  inventedHistory,
  inventedLeftMember,
  inventedList,
  meWithRoles,
  withCsrf,
} from '@/features/members/testFixtures'
import type { Role } from '@/api/me'
import { renderWithProviders } from '@/test/render'
import {
  emptyResponse,
  installFetch,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'members', ...options })
}

function mockList(roles: Role[]) {
  return installFetch(
    withCsrf(async (request) => {
      const url = new URL(request.url)

      if (url.pathname === '/api/v1/me') {
        return jsonResponse(meWithRoles(roles))
      }

      if (url.pathname === '/api/v1/members' && request.method === 'GET') {
        return jsonResponse(inventedList)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

function mockDetails(roles: Role[], details = inventedDetails) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/me') {
        return jsonResponse(meWithRoles(roles))
      }

      if (path === '/api/v1/members/7' && request.method === 'GET') {
        return jsonResponse(details)
      }

      if (path === '/api/v1/members/7/history') {
        return jsonResponse(inventedHistory)
      }

      if (path === '/api/v1/members/7/email' && request.method === 'PUT') {
        return emptyResponse(204)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

function detailsPage() {
  return (
    <Routes>
      <Route path="/members/:id" element={<MemberDetailsPage />} />
    </Routes>
  )
}

describe('Socios en modo consulta', () => {
  it('el Presidente ve la lista sin alta, importación, exportación ni edición', async () => {
    mockList(['President'])

    await renderWithProviders(<MembersListPage />, { route: '/members' })

    await screen.findByRole('heading', { name: t('Title_List') })
    expect(await screen.findByRole('link', { name: 'Júlia Ferrer Casals' })).toBeInTheDocument()

    expect(screen.queryByRole('link', { name: t('Action_New') })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: t('Action_Import') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Export') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_DownloadSample') })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: t('Action_Edit') })).not.toBeInTheDocument()
  })

  it('el Tesorero tampoco edita socios', async () => {
    mockList(['Treasurer'])

    await renderWithProviders(<MembersListPage />, { route: '/members' })

    await screen.findByRole('heading', { name: t('Title_List') })
    await screen.findByRole('link', { name: 'Júlia Ferrer Casals' })
    expect(screen.queryByRole('link', { name: t('Action_New') })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: t('Action_Edit') })).not.toBeInTheDocument()
  })

  it('el Secretario da de alta y exporta, pero no importa socios', async () => {
    mockList(['Secretary'])

    await renderWithProviders(<MembersListPage />, { route: '/members' })

    await screen.findByRole('heading', { name: t('Title_List') })
    await screen.findByRole('link', { name: 'Júlia Ferrer Casals' })
    expect(screen.getByRole('link', { name: t('Action_New') })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: t('Action_Export') })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: t('Action_Import') })).not.toBeInTheDocument()
  })

  it('el Admin ve además Importar', async () => {
    mockList(['Admin'])

    await renderWithProviders(<MembersListPage />, { route: '/members' })

    await screen.findByRole('heading', { name: t('Title_List') })
    await screen.findByRole('link', { name: 'Júlia Ferrer Casals' })
    expect(screen.getByRole('link', { name: t('Action_Import') })).toBeInTheDocument()
  })

  it('el Presidente consulta la ficha sin operar, pero puede cambiar el email', async () => {
    mockDetails(['President'])

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    await screen.findByRole('heading', { name: 'Júlia Ferrer Casals' })

    expect(screen.queryByRole('link', { name: t('Action_Edit') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Leave') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Invite_Send') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Rejoin') })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: t('Action_ChangeEmail') })).toBeInTheDocument()
  })

  it('el Tesorero ve Anonimizar en la ficha de un exsocio', async () => {
    mockDetails(['Treasurer'], {
      ...inventedDetails,
      member: inventedLeftMember,
      canAnonymize: true,
    })

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    expect(
      await screen.findByRole('button', { name: t('Action_Anonymize') }),
    ).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Action_Rejoin') })).not.toBeInTheDocument()
  })

  it('cambia el email de un cargo con el endpoint de la 243', async () => {
    const fetchMock = mockDetails(['Treasurer'])
    const user = userEvent.setup()

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    await user.click(await screen.findByRole('button', { name: t('Action_ChangeEmail') }))
    const dialog = await screen.findByRole('dialog')
    const field = within(dialog).getByLabelText(t('Field_NewEmail'))
    await user.clear(field)
    await user.type(field, 'nou@example.org')
    await user.click(within(dialog).getByRole('button', { name: t('Action_Save') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/members/7/email')).toHaveLength(1)
    })

    const [request] = requestsTo(fetchMock, '/api/v1/members/7/email')
    expect(request.method).toBe('PUT')
    expect(await request.json()).toEqual({ email: 'nou@example.org' })
  })

  it('el Presidente no ve «Cambiar email» en la ficha de un socio sin cargo', async () => {
    mockDetails(['President'], { ...inventedDetails, hasBoardRole: false })

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    await screen.findByRole('heading', { name: 'Júlia Ferrer Casals' })

    expect(screen.queryByRole('button', { name: t('Action_ChangeEmail') })).not.toBeInTheDocument()
  })

  it('el Secretario ve «Cambiar email» aunque el socio no tenga cargo', async () => {
    mockDetails(['Secretary'], { ...inventedDetails, hasBoardRole: false })

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    await screen.findByRole('heading', { name: 'Júlia Ferrer Casals' })

    expect(screen.getByRole('button', { name: t('Action_ChangeEmail') })).toBeInTheDocument()
  })

  it('el Secretario sí da de baja y edita', async () => {
    mockDetails(['Secretary'])

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    await screen.findByRole('heading', { name: 'Júlia Ferrer Casals' })
    expect(screen.getByRole('link', { name: t('Action_Edit') })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: t('Action_Leave') })).toBeInTheDocument()
  })
})

