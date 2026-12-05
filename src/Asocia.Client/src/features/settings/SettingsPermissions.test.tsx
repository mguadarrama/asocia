import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'

import { i18n } from '@/i18n'
import { AssociationSettingsPage } from '@/features/settings/AssociationSettingsPage'
import { PrivacySettingsPage } from '@/features/settings/PrivacySettingsPage'
import { PublicHomeSettingsPage } from '@/features/settings/PublicHomeSettingsPage'
import { RolesPage } from '@/features/settings/RolesPage'
import {
  inventedPrivacy,
  inventedRoles,
  inventedSettings,
  withCsrf,
} from '@/features/settings/testFixtures'
import { renderWithProviders } from '@/test/render'
import { installFetch, jsonResponse, problemResponse } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'settings', ...options })
}

function mockSettings() {
  return installFetch(
    withCsrf(async (request) => {
      const url = new URL(request.url)

      if (url.pathname === '/api/v1/settings' && request.method === 'GET') {
        return jsonResponse(inventedSettings)
      }
      if (url.pathname === '/api/v1/roles' && request.method === 'GET') {
        return jsonResponse(inventedRoles)
      }
      if (url.pathname === '/api/v1/privacy' && request.method === 'GET') {
        return jsonResponse(inventedPrivacy)
      }

      return problemResponse(404, 'not_found')
    }, ['President']),
  )
}

describe('Configuración en modo consulta (Presidente)', () => {
  it('la asociación se ve en solo lectura y sin Guardar', async () => {
    mockSettings()

    await renderWithProviders(<AssociationSettingsPage />, { route: '/settings' })

    expect(await screen.findByLabelText(t('Association_Name'))).toBeDisabled()
    expect(screen.queryByRole('button', { name: t('Association_Save') })).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: t('Association_Logo_Upload') }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('link', { name: i18n.t('Menu_Emails', { ns: 'email' }) }),
    ).not.toBeInTheDocument()
  })

  it('la portada se ve en solo lectura y sin Guardar', async () => {
    mockSettings()

    await renderWithProviders(<PublicHomeSettingsPage />, { route: '/settings/home' })

    expect(
      await screen.findByRole('checkbox', { name: t('PublicHome_Enabled') }),
    ).toBeDisabled()
    expect(screen.getByLabelText(t('PublicHome_PresentationEs'))).toBeDisabled()
    expect(
      screen.queryByRole('button', { name: t('PublicHome_Save') }),
    ).not.toBeInTheDocument()
  })

  it('los roles se ven, pero no se asignan ni se gestionan cuentas técnicas', async () => {
    mockSettings()

    await renderWithProviders(<RolesPage />, { route: '/settings/roles' })

    await screen.findByText('Júlia Ferrer Casals')

    expect(screen.queryByRole('button', { name: t('Roles_Save') })).not.toBeInTheDocument()
    expect(screen.getAllByRole('checkbox')[0]).toBeDisabled()
    expect(
      screen.queryByRole('heading', { name: t('SystemAccounts_Title') }),
    ).not.toBeInTheDocument()
    expect(screen.queryByText('admin1@example.org')).not.toBeInTheDocument()
  })

  it('la privacidad se lee sin Guardar ni anonimizar', async () => {
    mockSettings()

    await renderWithProviders(<PrivacySettingsPage />, { route: '/settings/privacy' })

    const notice = await screen.findByLabelText(t('Privacy_Notice_Label'))
    expect(notice).toHaveAttribute('readonly')
    expect(screen.queryByRole('button', { name: t('Privacy_Notice_Save') })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Privacy_Anonymize') })).not.toBeInTheDocument()
    expect(
      screen.queryByRole('link', { name: i18n.t('Menu_Emails', { ns: 'email' }) }),
    ).not.toBeInTheDocument()
  })
})
