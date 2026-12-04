import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import type { AuditList } from '@/features/settings/api'
import { AuditPage } from '@/features/settings/AuditPage'
import { withCsrf } from '@/features/settings/testFixtures'
import { renderWithProviders } from '@/test/render'
import {
  installFetch,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'settings', ...options })
}

const inventedAudit: AuditList = {
  items: [
    {
      id: 3,
      occurredAtUtc: '2026-12-04T09:15:00Z',
      actorMemberId: 1,
      actorName: 'Marta Puig',
      actorRoles: 'Admin',
      action: 'admin.action',
      targetType: '/members/{id}',
      targetId: '7',
      details: 'PUT',
    },
    {
      id: 2,
      occurredAtUtc: '2026-12-03T18:00:00Z',
      actorMemberId: 2,
      actorName: 'Júlia Ferrer',
      actorRoles: 'Secretary,Admin',
      action: 'members.export',
      targetType: null,
      targetId: null,
      details: null,
    },
    {
      id: 1,
      occurredAtUtc: '2026-12-02T12:00:00Z',
      actorMemberId: 2,
      actorName: 'Júlia Ferrer',
      actorRoles: 'Secretary,Admin',
      action: 'members.anonymize',
      targetType: 'member',
      targetId: '9',
      details: null,
    },
  ],
  totalCount: 3,
  page: 1,
  pageSize: 50,
  totalPages: 1,
}

function mockAuditApi(options?: { audit?: AuditList; auditError?: boolean }) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/audit' && request.method === 'GET') {
        if (options?.auditError) {
          return problemResponse(500, 'internal.error')
        }

        return jsonResponse(options?.audit ?? inventedAudit)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

describe('AuditPage', () => {
  it('pinta el registro con el actor, la acción y el objetivo', async () => {
    mockAuditApi()

    await renderWithProviders(<AuditPage />, { route: '/settings/audit' })

    expect(await screen.findByText('Marta Puig (Administrador)')).toBeInTheDocument()
    expect(screen.getByText(t('Audit_Action_admin_action'))).toBeInTheDocument()
    expect(screen.getByText('/members/{id} #7')).toBeInTheDocument()
    expect(screen.getByText('PUT')).toBeInTheDocument()
    expect(screen.getByText(t('Audit_Action_members_export'))).toBeInTheDocument()
    expect(screen.getByText(t('Audit_Target_Member', { p0: '9' }))).toBeInTheDocument()
  })

  it('muestra el estado vacío', async () => {
    mockAuditApi({
      audit: { ...inventedAudit, items: [], totalCount: 0, totalPages: 1 },
    })

    await renderWithProviders(<AuditPage />, { route: '/settings/audit' })

    expect(await screen.findByText(t('Audit_Empty'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockAuditApi({ auditError: true })

    await renderWithProviders(<AuditPage />, { route: '/settings/audit' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('pide la página siguiente del registro', async () => {
    const fetchMock = mockAuditApi({
      audit: { ...inventedAudit, totalPages: 2 },
    })
    const user = userEvent.setup({ delay: null })

    await renderWithProviders(<AuditPage />, { route: '/settings/audit' })

    await user.click(await screen.findByRole('button', { name: t('Audit_Next') }))

    await waitFor(() => {
      const requests = requestsTo(fetchMock, '/api/v1/audit')
      expect(new URL(requests[requests.length - 1].url).searchParams.get('page')).toBe('2')
    })
  })
})
