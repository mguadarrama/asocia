import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { EmailOutboxPage } from '@/features/settings/EmailOutboxPage'
import { inventedOutbox, withCsrf } from '@/features/settings/testFixtures'
import type { Outbox } from '@/features/settings/api'
import { renderWithProviders } from '@/test/render'
import {
  installFetch,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'email', ...options })
}

function mockOutboxApi(options?: { outbox?: Outbox; outboxError?: boolean }) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/email/outbox' && request.method === 'GET') {
        if (options?.outboxError) {
          return problemResponse(500, 'internal.error')
        }

        return jsonResponse(options?.outbox ?? inventedOutbox)
      }

      if (path === '/api/v1/email/outbox/retry' && request.method === 'POST') {
        return jsonResponse({ retried: 2 })
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

describe('EmailOutboxPage', () => {
  it('pinta el estado de la cola y los fallidos', async () => {
    mockOutboxApi()

    await renderWithProviders(<EmailOutboxPage />, { route: '/settings/email' })

    expect(await screen.findByText(t('Outbox_Pending'))).toBeInTheDocument()
    expect(screen.getByText(t('Outbox_SentToday'))).toBeInTheDocument()
    expect(screen.getByText(t('Outbox_DailyLimit'))).toBeInTheDocument()
    expect(screen.getByText(t('Outbox_Unlimited'))).toBeInTheDocument()
    expect(screen.getByText('Convocatòria inventada')).toBeInTheDocument()
    expect(
      screen.getByText(i18n.t('errors.smtp.rejected', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: t('Outbox_Retry') }),
    ).toBeInTheDocument()
  })

  it('muestra el estado vacío cuando no hay fallidos', async () => {
    mockOutboxApi({ outbox: { ...inventedOutbox, failedMessages: [] } })

    await renderWithProviders(<EmailOutboxPage />, { route: '/settings/email' })

    expect(await screen.findByText(t('Outbox_NoFailed'))).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('Outbox_Retry') })).not.toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockOutboxApi({ outboxError: true })

    await renderWithProviders(<EmailOutboxPage />, { route: '/settings/email' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('reintenta los fallidos', async () => {
    const fetchMock = mockOutboxApi()
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<EmailOutboxPage />, { route: '/settings/email' })

    await user.click(await screen.findByRole('button', { name: t('Outbox_Retry') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/email/outbox/retry')).toHaveLength(1)
    })

    expect(
      requestsTo(fetchMock, '/api/v1/email/outbox/retry')[0].method,
    ).toBe('POST')
    expect(await screen.findByText(t('Outbox_Retried'))).toBeInTheDocument()
  })
})
