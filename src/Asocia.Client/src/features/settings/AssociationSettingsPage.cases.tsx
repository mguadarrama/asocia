import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { AssociationSettingsPage } from '@/features/settings/AssociationSettingsPage'
import {
  inventedInboxStatus,
  inventedSettings,
  validationResponse,
  withCsrf,
} from '@/features/settings/testFixtures'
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

function mockSettingsApi(options?: {
  settings?: typeof inventedSettings
  settingsError?: boolean
  logoError?: boolean
}) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/settings' && request.method === 'GET') {
        if (options?.settingsError) {
          return problemResponse(500, 'internal.error')
        }

        return jsonResponse(options?.settings ?? inventedSettings)
      }

      if (path === '/api/v1/settings' && request.method === 'PUT') {
        return emptyResponse(204)
      }

      if (path === '/api/v1/settings/logo' && request.method === 'PUT') {
        if (options?.logoError) {
          return validationResponse({ logo: ['invalid_type'] })
        }

        return emptyResponse(204)
      }

      if (path === '/api/v1/settings/inbox' && request.method === 'GET') {
        return jsonResponse(inventedInboxStatus)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

describe('AssociationSettingsPage', () => {
  it('pinta los datos de la asociación', async () => {
    mockSettingsApi()

    await renderWithProviders(<AssociationSettingsPage />, { route: '/settings' })

    expect(
      await screen.findByDisplayValue(inventedSettings.name),
    ).toBeInTheDocument()
    expect(screen.getByLabelText(t('Association_ShortName'))).toHaveValue('Camí de Riu')
    expect(screen.getByLabelText(t('Association_TaxId'))).toHaveValue('G00000000')
    expect(screen.getByLabelText(t('Association_ContactEmail'))).toHaveValue(
      'contacte@example.org',
    )
    expect(screen.getByLabelText(t('Association_DefaultCulture'))).toHaveValue('ca')
    expect(screen.getByLabelText(t('Association_TimeZone'))).toHaveValue('Europe/Madrid')
    expect(screen.getByLabelText(t('Association_AnonymizeAfterYears'))).toHaveValue(5)
    expect(screen.getByAltText(t('Association_CurrentLogo'))).toBeInTheDocument()
  })

  it('muestra el estado del buzón de justificantes al administrador', async () => {
    mockSettingsApi()

    await renderWithProviders(<AssociationSettingsPage />, { route: '/settings' })

    expect(
      await screen.findByRole('heading', { name: t('Inbox_Title') }),
    ).toBeInTheDocument()
    expect(await screen.findByText(t('Inbox_State_Working'))).toBeInTheDocument()
    expect(screen.getByText(/Última lectura/)).toBeInTheDocument()
  })

  it('muestra que todavía no hay logo', async () => {
    mockSettingsApi({ settings: { ...inventedSettings, hasLogo: false } })

    await renderWithProviders(<AssociationSettingsPage />, { route: '/settings' })

    expect(await screen.findByText(t('Association_Logo_None'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockSettingsApi({ settingsError: true })

    await renderWithProviders(<AssociationSettingsPage />, { route: '/settings' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('guarda los ajustes con el cuerpo completo', async () => {
    const fetchMock = mockSettingsApi()
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<AssociationSettingsPage />, { route: '/settings' })

    const name = await screen.findByLabelText(t('Association_Name'))
    await user.clear(name)
    await user.type(name, 'Associació Nova')
    await user.click(screen.getByRole('button', { name: t('Association_Save') }))

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/settings').filter(
          (request) => request.method === 'PUT',
        ),
      ).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/settings').find(
      (item) => item.method === 'PUT',
    )
    expect(await request?.json()).toEqual({
      name: 'Associació Nova',
      shortName: 'Camí de Riu',
      taxId: 'G00000000',
      contactEmail: 'contacte@example.org',
      entityKind: 'Association',
      defaultCulture: 'ca',
      timeZoneId: 'Europe/Madrid',
      anonymizeAfterYears: 5,
    })
    expect(await screen.findByText(t('Association_Saved'))).toBeInTheDocument()
  })

  it('guarda el tipo de entidad cooperativa', async () => {
    const fetchMock = mockSettingsApi()
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<AssociationSettingsPage />, { route: '/settings' })

    await user.selectOptions(
      await screen.findByLabelText(t('Association_EntityKind')),
      'Cooperative',
    )
    await user.click(screen.getByRole('button', { name: t('Association_Save') }))

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/settings').filter(
          (request) => request.method === 'PUT',
        ),
      ).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/settings').find(
      (item) => item.method === 'PUT',
    )
    expect((await request?.json()).entityKind).toBe('Cooperative')
  })

  it('sube el logo nuevo al endpoint multipart', async () => {
    const fetchMock = mockSettingsApi({
      settings: { ...inventedSettings, hasLogo: false },
    })
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<AssociationSettingsPage />, { route: '/settings' })

    const file = new File(['<svg xmlns="http://www.w3.org/2000/svg"></svg>'], 'logo.svg', {
      type: 'image/svg+xml',
    })
    await user.upload(await screen.findByLabelText(t('Association_Logo')), file)
    await user.click(screen.getByRole('button', { name: t('Association_Logo_Upload') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/settings/logo')).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/settings/logo')[0]
    expect(request.method).toBe('PUT')
    expect(request.headers.get('content-type')).toContain('multipart/form-data')
    expect(request.body).not.toBeNull()
  })

  it('traduce el error de tipo del logo', async () => {
    mockSettingsApi({ logoError: true })
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<AssociationSettingsPage />, { route: '/settings' })

    const file = new File(['no es una imagen'], 'logo.png', { type: 'image/png' })
    await user.upload(await screen.findByLabelText(t('Association_Logo')), file)
    await user.click(screen.getByRole('button', { name: t('Association_Logo_Upload') }))

    expect(
      await screen.findByText(i18n.t('errors.validation.invalid_type', { ns: 'common' })),
    ).toBeInTheDocument()
  })
})
