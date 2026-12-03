import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { RolesPage } from '@/features/settings/RolesPage'
import { inventedRoles, withCsrf } from '@/features/settings/testFixtures'
import type { Roles } from '@/features/settings/api'
import { renderWithProviders } from '@/test/render'
import {
  emptyResponse,
  installFetch,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'settings', ...options })
}

function mockRolesApi(options?: { roles?: Roles; rolesError?: boolean }) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/roles' && request.method === 'GET') {
        if (options?.rolesError) {
          return problemResponse(500, 'internal.error')
        }

        return jsonResponse(options?.roles ?? inventedRoles)
      }

      if (path === '/api/v1/roles/system-accounts' && request.method === 'POST') {
        return jsonResponse({ memberId: 3 }, 201)
      }

      if (path.startsWith('/api/v1/roles/')) {
        return emptyResponse(204)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

describe('RolesPage', () => {
  it('pinta los socios con cargos y las cuentas técnicas', async () => {
    mockRolesApi()

    await renderWithProviders(<RolesPage />, { route: '/settings/roles' })

    expect(await screen.findByText('Júlia Ferrer Casals')).toBeInTheDocument()
    expect(screen.getByText('Pau Vidal Rius')).toBeInTheDocument()
    expect(screen.getByText('Marta Puig Soler')).toBeInTheDocument()
    expect(screen.getByText('Tècnic Suport')).toBeInTheDocument()
    expect(screen.getByText(t('SystemAccounts_Self'))).toBeInTheDocument()
    expect(screen.getByText(t('SystemAccounts_Inactive'))).toBeInTheDocument()
  })

  it('muestra el estado vacío de socios con cargos', async () => {
    mockRolesApi({ roles: { ...inventedRoles, members: [] } })

    await renderWithProviders(<RolesPage />, { route: '/settings/roles' })

    expect(await screen.findByText(t('Roles_NoRoleHolders'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockRolesApi({ rolesError: true })

    await renderWithProviders(<RolesPage />, { route: '/settings/roles' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('guarda los roles del socio con el endpoint y el cuerpo correctos', async () => {
    const fetchMock = mockRolesApi()
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<RolesPage />, { route: '/settings/roles' })

    const card = await screen.findByRole('group', { name: 'Júlia Ferrer Casals' })
    await user.click(within(card).getByRole('checkbox', { name: t('Roles_Role_Admin') }))
    await user.click(within(card).getByRole('button', { name: t('Roles_Save') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/roles/7')).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/roles/7')[0]
    expect(request.method).toBe('PUT')
    expect(await request.json()).toEqual({ roles: ['Secretary', 'Admin'] })
    expect(await within(card).findByText(t('Roles_Saved'))).toBeInTheDocument()
  })

  it('crea una cuenta técnica', async () => {
    const fetchMock = mockRolesApi()
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<RolesPage />, { route: '/settings/roles' })

    await user.type(await screen.findByLabelText(t('SystemAccounts_Name')), 'Nova Tècnica')
    await user.type(screen.getByLabelText(t('SystemAccounts_Email')), 'tecnica@example.org')
    await user.click(screen.getByRole('button', { name: t('SystemAccounts_Create') }))

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/roles/system-accounts').filter(
          (request) => request.method === 'POST',
        ),
      ).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/roles/system-accounts').find(
      (item) => item.method === 'POST',
    )
    expect(await request?.json()).toEqual({
      firstName: 'Nova Tècnica',
      email: 'tecnica@example.org',
    })
    expect(await screen.findByText(t('SystemAccounts_Created'))).toBeInTheDocument()
  })

  it('desactiva y activa una cuenta técnica', async () => {
    const fetchMock = mockRolesApi()
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<RolesPage />, { route: '/settings/roles' })

    const active = await screen.findByRole('group', { name: 'Marta Puig Soler' })
    await user.click(
      within(active).getByRole('button', { name: t('SystemAccounts_Deactivate') }),
    )

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/roles/system-accounts/1/deactivate'),
      ).toHaveLength(1)
    })

    const inactive = screen.getByRole('group', { name: 'Tècnic Suport' })
    await user.click(
      within(inactive).getByRole('button', { name: t('SystemAccounts_Activate') }),
    )

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/roles/system-accounts/2/activate'),
      ).toHaveLength(1)
    })
  })

  it('borra una cuenta técnica solo tras confirmar', async () => {
    const fetchMock = mockRolesApi()
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<RolesPage />, { route: '/settings/roles' })

    const card = await screen.findByRole('group', { name: 'Marta Puig Soler' })
    await user.click(within(card).getByRole('button', { name: t('SystemAccounts_Delete') }))

    const dialog = await screen.findByRole('dialog')
    expect(
      within(dialog).getByText(
        t('SystemAccounts_Delete_Confirm', { p0: 'admin1@example.org' }),
      ),
    ).toBeInTheDocument()

    await user.click(within(dialog).getByRole('button', { name: t('SystemAccounts_Delete') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/roles/system-accounts/1')).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/roles/system-accounts/1')[0]
    expect(request.method).toBe('DELETE')
  })
})
