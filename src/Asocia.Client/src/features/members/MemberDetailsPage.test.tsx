import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router'

import type { Role } from '@/api/me'
import { i18n } from '@/i18n'
import { MemberDetailsPage } from '@/features/members/MemberDetailsPage'
import { formatAmount, formatDateTime } from '@/features/members/format'
import {
  inventedDetails,
  inventedHistory,
  inventedLeftMember,
  inventedMember,
  meWithRoles,
  withCsrf,
} from '@/features/members/testFixtures'
import type { MemberDetails, MemberHistory } from '@/features/members/types'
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

/** Intl mete un espacio duro antes del euro: Testing Library normaliza. */
function normalizeMoney(value: string): string {
  return value.replace(/\u00a0/g, ' ')
}

function detailsPage() {
  return (
    <Routes>
      <Route path="/members/:id" element={<MemberDetailsPage />} />
    </Routes>
  )
}

function mockDetailsApi(options?: {
  details?: MemberDetails
  detailsAfterLeave?: MemberDetails
  leaveResponse?: Promise<Response>
  history?: MemberHistory
  meRoles?: Role[]
  detailsError?: boolean
  onAction?: (request: Request) => Response | null
}) {
  let details = options?.details ?? inventedDetails

  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname
      const action = options?.onAction?.(request)
      if (action) {
        return action
      }

      if (path === '/api/v1/me') {
        return jsonResponse(meWithRoles(options?.meRoles ?? ['Secretary']))
      }

      if (path === '/api/v1/members/7' && request.method === 'GET') {
        if (options?.detailsError) {
          return problemResponse(404, 'members.not_found')
        }

        return jsonResponse(details)
      }

      if (path === '/api/v1/members/7/history') {
        return jsonResponse(options?.history ?? inventedHistory)
      }

      if (path === '/api/v1/members/7/invitations') {
        return jsonResponse({ sent: true })
      }

      if (path === '/api/v1/members/7/leave-form') {
        return jsonResponse({
          member: inventedMember,
          defaultLeftOn: '2026-12-03',
          chargesToCancel: 2,
        })
      }

      if (path === '/api/v1/members/7/rejoin-form') {
        return jsonResponse({ member: inventedLeftMember, today: '2026-12-03' })
      }

      if (path === '/api/v1/members/7/leave') {
        if (options?.detailsAfterLeave) {
          details = options.detailsAfterLeave
        }

        return options?.leaveResponse ?? emptyResponse(204)
      }

      if (path === '/api/v1/members/7/rejoin') {
        return emptyResponse(204)
      }

      if (path === '/api/v1/members/7/convert-to-system-account') {
        return emptyResponse(204)
      }

      if (path === '/api/v1/members/7/anonymize') {
        return emptyResponse(204)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

describe('MemberDetailsPage', () => {
  it('pinta la ficha y el historial', async () => {
    mockDetailsApi()

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    expect(await screen.findByText('Júlia Ferrer Casals')).toBeInTheDocument()
    expect(screen.getByText('socia1@example.org')).toBeInTheDocument()
    expect(await screen.findByText(t('History_Joined'))).toBeInTheDocument()
    expect(
      screen.getByText(
        t('History_LeaveUpdated') + ' (01/11/2026 → 02/11/2026; Voluntary)',
      ),
    ).toBeInTheDocument()
  })

  it('traduce el error de la API de la ficha', async () => {
    mockDetailsApi({ detailsError: true })

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    expect(
      await screen.findByText(i18n.t('errors.members.not_found', { ns: 'common' })),
    ).toBeInTheDocument()
  })

  it('envía la invitación al endpoint del socio', async () => {
    const fetchMock = mockDetailsApi()
    const user = userEvent.setup()

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    await user.click(await screen.findByRole('button', { name: t('Invite_Send') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/members/7/invitations')).toHaveLength(1)
    })
    expect(await screen.findByText(t('Invite_Sent'))).toBeInTheDocument()
  })

  it('da de baja con la fecha y el motivo elegidos', async () => {
    const fetchMock = mockDetailsApi()
    const user = userEvent.setup()

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    await user.click(await screen.findByRole('button', { name: t('Action_Leave') }))

    const dialog = await screen.findByRole('dialog')
    await screen.findByDisplayValue('2026-12-03')
    await user.selectOptions(
      within(dialog).getByLabelText(t('Field_LeaveReason')),
      'Voluntary',
    )
    await user.click(
      within(dialog).getByRole('button', { name: t('Action_ConfirmLeave') }),
    )

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/members/7/leave')).toHaveLength(1)
    })

    const [request] = requestsTo(fetchMock, '/api/v1/members/7/leave')
    expect(request.method).toBe('POST')
    expect(await request.json()).toEqual({
      leftOn: '2026-12-03',
      leaveReason: 'Voluntary',
    })
  })

  it('muestra el aviso de baja aunque el diálogo desaparezca antes de que responda la baja', async () => {
    let releaseLeave: (response: Response) => void = () => {}
    const pendingLeave = new Promise<Response>((resolve) => {
      releaseLeave = resolve
    })

    const fetchMock = mockDetailsApi({
      detailsAfterLeave: { ...inventedDetails, member: inventedLeftMember },
      leaveResponse: pendingLeave,
    })
    const user = userEvent.setup()

    const { queryClient } = await renderWithProviders(detailsPage(), { route: '/members/7' })

    await user.click(await screen.findByRole('button', { name: t('Action_Leave') }))

    const dialog = await screen.findByRole('dialog')
    await screen.findByDisplayValue('2026-12-03')
    await user.selectOptions(
      within(dialog).getByLabelText(t('Field_LeaveReason')),
      'Voluntary',
    )
    await user.click(
      within(dialog).getByRole('button', { name: t('Action_ConfirmLeave') }),
    )

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/members/7/leave')).toHaveLength(1)
    })

    // La ficha se refresca mientras la baja sigue en el servidor: ya no está
    // activa, así que el diálogo (y sus callbacks de `mutate`) desaparecen.
    await queryClient.refetchQueries({ queryKey: ['members', 'details', 7] })
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    })

    // La baja termina bien: el aviso tiene que verse igualmente.
    releaseLeave(emptyResponse(204))

    expect(await screen.findByText(t('Leave_Done'))).toBeInTheDocument()
  })

  it('corrige la baja con un PUT', async () => {
    const fetchMock = mockDetailsApi({
      details: { ...inventedDetails, member: inventedLeftMember },
    })
    const user = userEvent.setup()

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    await user.click(
      await screen.findByRole('button', { name: t('Action_EditLeave') }),
    )

    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText(t('Field_LeftOn'))).toHaveValue('2026-11-01')
    await user.click(within(dialog).getByRole('button', { name: t('Action_Save') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/members/7/leave')).toHaveLength(1)
    })

    const [request] = requestsTo(fetchMock, '/api/v1/members/7/leave')
    expect(request.method).toBe('PUT')
    expect(await request.json()).toEqual({
      leftOn: '2026-11-01',
      leaveReason: 'Voluntary',
    })
  })

  it('reingresa con la nueva fecha de alta', async () => {
    const fetchMock = mockDetailsApi({
      details: { ...inventedDetails, member: inventedLeftMember },
    })
    const user = userEvent.setup()

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    await user.click(await screen.findByRole('button', { name: t('Action_Rejoin') }))

    const dialog = await screen.findByRole('dialog')
    await screen.findByDisplayValue('2026-12-03')
    await user.click(
      within(dialog).getByRole('button', { name: t('Action_ConfirmRejoin') }),
    )

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/members/7/rejoin')).toHaveLength(1)
    })

    const [request] = requestsTo(fetchMock, '/api/v1/members/7/rejoin')
    expect(request.method).toBe('POST')
    expect(await request.json()).toEqual({ joinedOn: '2026-12-03' })
  })

  it('convierte en cuenta técnica solo tras confirmar', async () => {
    const fetchMock = mockDetailsApi({
      details: { ...inventedDetails, canConvertToSystemAccount: true },
    })
    const user = userEvent.setup()

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    await user.click(
      await screen.findByRole('button', { name: t('Action_ConvertToSystemAccount') }),
    )

    const dialog = await screen.findByRole('dialog')
    await user.click(
      within(dialog).getByRole('button', { name: t('Action_ConvertToSystemAccount') }),
    )

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/members/7/convert-to-system-account'),
      ).toHaveLength(1)
    })
  })

  it('anonimiza con el número y la marca de supresión', async () => {
    const fetchMock = mockDetailsApi({
      details: {
        ...inventedDetails,
        member: inventedLeftMember,
        canAnonymize: true,
        requiresSuppressionRequest: true,
        hasPendingCharges: true,
      },
    })
    const user = userEvent.setup()

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    await user.click(await screen.findByRole('button', { name: t('Action_Anonymize') }))

    const dialog = await screen.findByRole('dialog')
    const confirm = within(dialog).getByRole('button', { name: t('Action_Anonymize') })
    expect(confirm).toBeDisabled()

    await user.type(
      within(dialog).getByLabelText(t('Anonymize_ConfirmLabel', { p0: '12' })),
      '12',
    )
    expect(confirm).toBeDisabled()

    await user.click(
      within(dialog).getByRole('checkbox', { name: t('Anonymize_RequestLabel') }),
    )
    expect(confirm).toBeEnabled()

    await user.click(confirm)

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/members/7/anonymize')).toHaveLength(1)
    })

    const [request] = requestsTo(fetchMock, '/api/v1/members/7/anonymize')
    expect(await request.json()).toEqual({
      confirmation: '12',
      atMemberRequest: true,
    })
  })

  it('un tesorero ve la ficha pero no las acciones de gestión', async () => {
    mockDetailsApi({ meRoles: ['Treasurer'] })

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    await screen.findByText('Júlia Ferrer Casals')
    expect(
      screen.queryByRole('button', { name: t('Action_Leave') }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: t('Action_EditLeave') }),
    ).not.toBeInTheDocument()
  })

  it('enseña cuándo se envió la última invitación', async () => {
    mockDetailsApi({
      details: {
        ...inventedDetails,
        invitationStatus: 'sent',
        invitationStatusAtUtc: '2026-12-01T10:00:00Z',
      },
    })

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    expect(
      await screen.findByText(
        t('Invitation_Sent', { p0: formatDateTime('2026-12-01T10:00:00Z') }),
      ),
    ).toBeInTheDocument()
  })

  it('avisa cuando no se pudo enviar la invitación', async () => {
    mockDetailsApi({
      details: { ...inventedDetails, invitationStatus: 'failed' },
    })

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    expect(await screen.findByText(t('Invitation_Failed'))).toBeInTheDocument()
  })

  it('enseña el capital social de una cooperativa y apunta un movimiento', async () => {
    const fetchMock = mockDetailsApi({
      details: { ...inventedDetails, capitalEnabled: true },
      meRoles: ['Treasurer'],
      onAction: (request) => {
        const path = new URL(request.url).pathname
        if (path !== '/api/v1/members/7/capital') {
          return null
        }

        if (request.method === 'GET') {
          return jsonResponse({
            memberId: 7,
            balance: 150,
            entries: [
              {
                id: 1,
                entryDate: '2026-03-01',
                amount: 200,
                concept: 'Aportación inicial',
                recordedByMemberId: 1,
                recordedByName: 'Marta Puig',
                createdAtUtc: '2026-03-01T10:00:00Z',
              },
              {
                id: 2,
                entryDate: '2026-04-01',
                amount: -50,
                concept: null,
                recordedByMemberId: 1,
                recordedByName: 'Marta Puig',
                createdAtUtc: '2026-04-01T10:00:00Z',
              },
            ],
          })
        }

        return jsonResponse(
          {
            id: 3,
            entryDate: '2026-05-01',
            amount: 25,
            concept: null,
            recordedByMemberId: 1,
            recordedByName: null,
            createdAtUtc: '2026-05-01T10:00:00Z',
          },
          201,
        )
      },
    })
    const user = userEvent.setup()

    await renderWithProviders(detailsPage(), { route: '/members/7' })

    expect(await screen.findByText(t('Capital_Title'))).toBeInTheDocument()
    expect(
      await screen.findByText(
        normalizeMoney(t('Capital_Balance', { p0: formatAmount(150, i18n.language) })),
      ),
    ).toBeInTheDocument()
    expect(screen.getByText(/Sin concepto/)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: t('Action_AddCapital') }))

    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByLabelText(t('Capital_Field_Amount')), '25')
    await user.click(within(dialog).getByRole('button', { name: t('Action_Add') }))

    await waitFor(() => {
      const posts = requestsTo(fetchMock, '/api/v1/members/7/capital').filter(
        (request) => request.method === 'POST',
      )
      expect(posts).toHaveLength(1)
    })

    const post = requestsTo(fetchMock, '/api/v1/members/7/capital').find(
      (request) => request.method === 'POST',
    )
    const body = await post?.json()
    expect(body.amount).toBe(25)
    expect(body.entryDate).toBeTruthy()
  })
})
