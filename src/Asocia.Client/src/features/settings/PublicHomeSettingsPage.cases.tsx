import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { PublicHomeSettingsPage } from '@/features/settings/PublicHomeSettingsPage'
import {
  inventedSettings,
  validationResponse,
  withCsrf,
} from '@/features/settings/testFixtures'
import { renderWithProviders } from '@/test/render'
import { emptyResponse, installFetch, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'settings', ...options })
}

function mockPublicHomeApi(options?: { invalid?: boolean }) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/settings' && request.method === 'GET') {
        return jsonResponse(inventedSettings)
      }

      if (path === '/api/v1/settings' && request.method === 'PUT') {
        if (options?.invalid) {
          return validationResponse({ publicPresentationEs: ['max_length'] })
        }

        return emptyResponse(204)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

describe('PublicHomeSettingsPage', () => {
  it('pinta el contenido actual de la portada', async () => {
    mockPublicHomeApi()

    await renderWithProviders(<PublicHomeSettingsPage />, { route: '/settings/home' })

    expect(
      await screen.findByRole('checkbox', { name: t('PublicHome_Enabled') }),
    ).toBeChecked()
    expect(screen.getByLabelText(t('PublicHome_PresentationEs'))).toHaveValue(
      inventedSettings.publicPresentationEs,
    )
    expect(screen.getByLabelText(t('PublicHome_PresentationCa'))).toHaveValue(
      inventedSettings.publicPresentationCa,
    )
    expect(screen.getByLabelText(t('PublicHome_ContactEmail'))).toHaveValue(
      inventedSettings.contactEmail,
    )
    expect(screen.getByLabelText(t('PublicHome_Phone'))).toHaveValue(
      inventedSettings.publicPhone,
    )
    expect(screen.getByLabelText(t('PublicHome_Address'))).toHaveValue(
      inventedSettings.publicAddress,
    )
  })

  it('guarda la portada sin pisar el resto de ajustes', async () => {
    const fetchMock = mockPublicHomeApi()
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<PublicHomeSettingsPage />, { route: '/settings/home' })

    const enabled = await screen.findByRole('checkbox', { name: t('PublicHome_Enabled') })
    await user.click(enabled)
    const presentation = screen.getByLabelText(t('PublicHome_PresentationEs'))
    await user.clear(presentation)
    await user.type(presentation, 'Nuevo texto de presentación.')
    const phone = screen.getByLabelText(t('PublicHome_Phone'))
    await user.clear(phone)
    await user.type(phone, '600111222')
    await user.click(screen.getByRole('button', { name: t('PublicHome_Save') }))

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
      name: inventedSettings.name,
      shortName: inventedSettings.shortName,
      taxId: inventedSettings.taxId,
      contactEmail: inventedSettings.contactEmail,
      entityKind: inventedSettings.entityKind,
      defaultCulture: inventedSettings.defaultCulture,
      timeZoneId: inventedSettings.timeZoneId,
      anonymizeAfterYears: inventedSettings.anonymizeAfterYears,
      publicHomeEnabled: false,
      publicPresentationEs: 'Nuevo texto de presentación.',
      publicPresentationCa: inventedSettings.publicPresentationCa,
      publicPhone: '600111222',
      publicAddress: inventedSettings.publicAddress,
    })
    expect(await screen.findByText(t('PublicHome_Saved'))).toBeInTheDocument()
  })

  it('traduce el error de longitud del servidor', async () => {
    mockPublicHomeApi({ invalid: true })
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<PublicHomeSettingsPage />, { route: '/settings/home' })

    await user.click(await screen.findByRole('button', { name: t('PublicHome_Save') }))

    expect(
      await screen.findByText(i18n.t('errors.validation.max_length', { ns: 'common' })),
    ).toBeInTheDocument()
  })
})
