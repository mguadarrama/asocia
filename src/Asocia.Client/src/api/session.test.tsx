import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes, useNavigate } from 'react-router'

import type { Me } from '@/api/me'
import { i18n } from '@/i18n'
import { VerifyPage } from '@/features/auth/VerifyPage'
import { formatMoney } from '@/features/fees/format'
import type { MyFees } from '@/features/fees/useMyFees'
import { HomePage } from '@/features/home/HomePage'
import { renderWithProviders } from '@/test/render'
import {
  installFetch,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

const memberA: Me = {
  memberId: 1,
  displayName: 'Socia A',
  email: 'socia-a@example.org',
  roles: [],
  isSystemAccount: false,
}

const memberB: Me = {
  memberId: 2,
  displayName: 'Socia B',
  email: 'socia-b@example.org',
  roles: [],
  isSystemAccount: false,
}

function feesFor(member: Me, totalPending: number): MyFees {
  return {
    totalPending,
    rows: [
      {
        id: member.memberId,
        memberId: member.memberId,
        memberNumber: member.memberId,
        memberName: member.displayName,
        feeTypeName: 'Cuota mensual',
        concept: `Cuota de ${member.displayName}`,
        periodStart: '2026-03-01',
        periodEnd: '2026-03-31',
        amount: totalPending,
        dueDate: '2026-03-31',
        cancelledAtUtc: null,
        cancelReason: null,
        paid: 0,
        pending: totalPending,
        status: 'Pending',
        overdue: false,
        payments: [],
      },
    ],
  }
}

function money(value: number): string {
  return formatMoney(value, 'es').replace(/\u00a0/g, ' ')
}

function Harness() {
  const navigate = useNavigate()

  return (
    <>
      <button
        type="button"
        onClick={() => {
          window.history.replaceState({}, '', '/app/auth/verify?token=invented-token')
          navigate('/auth/verify')
        }}
      >
        ir-a-verify
      </button>
      <Routes>
        <Route path="/" element={<HomePage />} />
        <Route path="/auth/verify" element={<VerifyPage />} />
      </Routes>
    </>
  )
}

describe('Cambio de identidad en la misma pestaña', () => {
  it('no enseña las cuotas de la sesión anterior mientras carga la nueva', async () => {
    let current = memberA
    let releaseB: () => void = () => {}
    const bFeesGate = new Promise<void>((resolve) => {
      releaseB = resolve
    })

    const fetchMock = installFetch(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/me') {
        return jsonResponse(current)
      }
      if (path === '/api/v1/me/fees') {
        if (current.memberId === memberA.memberId) {
          return jsonResponse(feesFor(memberA, 11))
        }
        // La respuesta de B se retiene para poder mirar la pantalla mientras carga.
        await bFeesGate
        return jsonResponse(feesFor(memberB, 22))
      }
      if (path === '/api/v1/auth/csrf') {
        return jsonResponse({ token: 'invented-csrf' })
      }
      if (path === '/api/v1/auth/verify') {
        current = memberB
        return jsonResponse(memberB)
      }

      return problemResponse(404, 'not_found')
    })

    const user = userEvent.setup()
    await renderWithProviders(<Harness />)

    expect(await screen.findByText(money(11))).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'ir-a-verify' }))
    await user.click(
      screen.getByRole('button', { name: i18n.t('Verify_Submit', { ns: 'auth' }) }),
    )

    await waitFor(() =>
      expect(requestsTo(fetchMock, '/api/v1/me/fees')).toHaveLength(2),
    )
    // B aún no ha contestado: no puede verse nada de A.
    expect(screen.queryByText(money(11))).not.toBeInTheDocument()

    releaseB()

    expect(await screen.findByText(money(22))).toBeInTheDocument()
    expect(screen.queryByText(money(11))).not.toBeInTheDocument()
  })
})
