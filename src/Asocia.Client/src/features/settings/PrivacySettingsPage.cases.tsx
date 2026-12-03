import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { PrivacySettingsPage } from '@/features/settings/PrivacySettingsPage'
import {
  inventedPrivacy,
  problemWithDetail,
  withCsrf,
} from '@/features/settings/testFixtures'
import type { Privacy } from '@/features/settings/api'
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

function mockPrivacyApi(options?: {
  privacy?: Privacy
  privacyError?: boolean
  mismatch?: boolean
}) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/privacy' && request.method === 'GET') {
        if (options?.privacyError) {
          return problemResponse(500, 'internal.error')
        }

        return jsonResponse(options?.privacy ?? inventedPrivacy)
      }

      if (path === '/api/v1/privacy/notice' && request.method === 'PUT') {
        return emptyResponse(204)
      }

      if (path === '/api/v1/privacy/anonymize-all' && request.method === 'POST') {
        return jsonResponse({ anonymized: inventedPrivacy.candidates.length })
      }

      if (path.endsWith('/anonymize') && request.method === 'POST') {
        if (options?.mismatch) {
          return problemWithDetail(400, 'settings.confirmation_mismatch', '3')
        }

        return jsonResponse({ anonymized: 1 })
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

describe('PrivacySettingsPage', () => {
  it('pinta el aviso y los exsocios que se pueden anonimizar', async () => {
    mockPrivacyApi()

    await renderWithProviders(<PrivacySettingsPage />, { route: '/settings/privacy' })

    expect(
      await screen.findByLabelText(t('Privacy_Notice_Label')),
    ).toHaveValue(inventedPrivacy.privacyNotice)
    expect(screen.getByText('Antoni Serra Valls')).toBeInTheDocument()
    expect(screen.getByText('Rosa Miralles Pou')).toBeInTheDocument()
    expect(screen.getByText(t('Privacy_PendingCharges'))).toBeInTheDocument()
    expect(
      screen.getByText(
        t('Privacy_Candidates_Count', { p0: 2, p1: inventedPrivacy.anonymizeAfterYears }),
      ),
    ).toBeInTheDocument()
  })

  it('muestra el estado vacío cuando no hay candidatos', async () => {
    mockPrivacyApi({ privacy: { ...inventedPrivacy, candidates: [] } })

    await renderWithProviders(<PrivacySettingsPage />, { route: '/settings/privacy' })

    expect(await screen.findByText(t('Privacy_Candidates_Empty'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockPrivacyApi({ privacyError: true })

    await renderWithProviders(<PrivacySettingsPage />, { route: '/settings/privacy' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('guarda el aviso de privacidad', async () => {
    const fetchMock = mockPrivacyApi()
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<PrivacySettingsPage />, { route: '/settings/privacy' })

    const notice = await screen.findByLabelText(t('Privacy_Notice_Label'))
    await user.clear(notice)
    await user.type(notice, 'Aviso nuevo inventado.')
    await user.click(screen.getByRole('button', { name: t('Privacy_Notice_Save') }))

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/privacy/notice').filter(
          (request) => request.method === 'PUT',
        ),
      ).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/privacy/notice')[0]
    expect(await request.json()).toEqual({ privacyNotice: 'Aviso nuevo inventado.' })
    expect(await screen.findByText(t('Privacy_Notice_Saved'))).toBeInTheDocument()
  })

  it('anonimiza un exsocio escribiendo su número de socio', async () => {
    const fetchMock = mockPrivacyApi()
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<PrivacySettingsPage />, { route: '/settings/privacy' })

    const card = await screen.findByRole('group', { name: 'Antoni Serra Valls' })
    await user.click(within(card).getByRole('button', { name: t('Privacy_Anonymize') }))

    const dialog = await screen.findByRole('dialog')
    await user.type(
      within(dialog).getByLabelText(t('Privacy_ConfirmLabel', { p0: 3 })),
      '3',
    )
    await user.click(
      within(dialog).getByRole('button', { name: t('Privacy_Anonymize') }),
    )

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/privacy/candidates/21/anonymize'),
      ).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/privacy/candidates/21/anonymize')[0]
    expect(await request.json()).toEqual({ confirmation: '3' })
    expect(
      await screen.findByText(t('Privacy_Anonymized', { p0: 1 })),
    ).toBeInTheDocument()
  })

  it('anonimiza todos escribiendo la cantidad', async () => {
    const fetchMock = mockPrivacyApi()
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<PrivacySettingsPage />, { route: '/settings/privacy' })

    await user.click(
      await screen.findByRole('button', { name: t('Privacy_AnonymizeAll') }),
    )

    const dialog = await screen.findByRole('dialog')
    await user.type(
      within(dialog).getByLabelText(t('Privacy_ConfirmAllLabel', { p0: 2 })),
      '2',
    )
    await user.click(
      within(dialog).getByRole('button', { name: t('Privacy_AnonymizeAll') }),
    )

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/privacy/anonymize-all')).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/privacy/anonymize-all')[0]
    expect(await request.json()).toEqual({ confirmation: '2' })
    expect(
      await screen.findByText(t('Privacy_Anonymized', { p0: 2 })),
    ).toBeInTheDocument()
  })

  it('usa el detalle de confirmation_mismatch para decir qué había que escribir', async () => {
    mockPrivacyApi({ mismatch: true })
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<PrivacySettingsPage />, { route: '/settings/privacy' })

    const card = await screen.findByRole('group', { name: 'Antoni Serra Valls' })
    await user.click(within(card).getByRole('button', { name: t('Privacy_Anonymize') }))

    const dialog = await screen.findByRole('dialog')
    await user.type(
      within(dialog).getByLabelText(t('Privacy_ConfirmLabel', { p0: 3 })),
      '9',
    )
    await user.click(
      within(dialog).getByRole('button', { name: t('Privacy_Anonymize') }),
    )

    expect(
      await screen.findByText(
        i18n.t('errors.settings.confirmation_mismatch', {
          ns: 'common',
          p0: '3',
        }),
      ),
    ).toBeInTheDocument()
  })
})
