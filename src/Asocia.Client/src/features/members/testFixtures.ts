import { inventedMe, type FetchHandler } from '@/test/fetch'
import type { Me, Role } from '@/api/me'

import type {
  MemberDetails,
  MemberHistory,
  MemberList,
  MemberSummary,
} from './types'

export function meWithRoles(roles: Role[]): Me {
  return { ...inventedMe, roles }
}

export const inventedMember: MemberSummary = {
  id: 7,
  memberNumber: 12,
  firstName: 'Júlia',
  lastName: 'Ferrer Casals',
  fullName: 'Júlia Ferrer Casals',
  email: 'socia1@example.org',
  phone: '600111222',
  nationalId: '00000001R',
  alias: 'Júlia F.',
  coHolderName: null,
  joinedOn: '2025-01-15',
  leftOn: null,
  leaveReason: null,
  isActive: true,
  recurringFeeTypeId: 3,
  recurringFeeTypeName: 'Quota mensual',
  recurringFeeAmount: 12.5,
  effectiveRecurringFeeAmount: 12.5,
  invitedAtUtc: null,
  lastLoginAtUtc: null,
  anonymizedAtUtc: null,
}

export const inventedLeftMember: MemberSummary = {
  ...inventedMember,
  isActive: false,
  leftOn: '2026-11-01',
  leaveReason: 'Voluntary',
}

export const inventedList: MemberList = {
  items: [
    inventedMember,
    {
      ...inventedMember,
      id: 8,
      memberNumber: 13,
      firstName: 'Pau',
      lastName: 'Vidal Rius',
      fullName: 'Pau Vidal Rius',
      email: 'soci2@example.org',
      alias: null,
    },
  ],
  totalCount: 2,
  page: 1,
  pageSize: 50,
  totalPages: 1,
  status: 'active',
  capitalEnabled: false,
}

export const inventedDetails: MemberDetails = {
  member: inventedMember,
  isAnonymized: false,
  canAnonymize: false,
  requiresSuppressionRequest: false,
  hasPendingCharges: false,
  retentionElapsed: true,
  canConvertToSystemAccount: false,
  hasBoardRole: true,
  invitationStatus: 'none',
  invitationStatusAtUtc: null,
  capitalEnabled: false,
}

export const inventedHistory: MemberHistory = {
  items: [
    {
      kind: 'Joined',
      occurredAtUtc: '2025-01-15T09:30:00Z',
      byMemberId: 1,
      actorName: 'Marta Puig',
      details: null,
    },
    {
      kind: 'LeaveUpdated',
      occurredAtUtc: '2026-11-02T10:00:00Z',
      byMemberId: 1,
      actorName: 'Marta Puig',
      details: '2026-11-01 → 2026-11-02; Voluntary',
    },
  ],
}

/** Respuesta CSV inventada, como la del endpoint de exportación. */
export function csvResponse(filename: string): Response {
  return new Response('MemberNumber;FirstName\n1;Júlia\n', {
    status: 200,
    headers: {
      'content-type': 'text/csv; charset=utf-8',
      'content-disposition': `attachment; filename="${filename}"`,
    },
  })
}

/** Respuesta ProblemDetails con errores por campo. */
export function validationResponse(errors: Record<string, string[]>): Response {
  return new Response(
    JSON.stringify({ status: 400, code: 'validation.failed', errors }),
    {
      status: 400,
      headers: { 'content-type': 'application/problem+json' },
    },
  )
}

/** Envuelve un manejador para no repetir el CSRF en cada test. */
export function withCsrf(handler: FetchHandler): FetchHandler {
  return (request) => {
    const path = new URL(request.url).pathname
    if (path === '/api/v1/auth/csrf') {
      return new Response(JSON.stringify({ token: 'invented-csrf' }), {
        status: 200,
        headers: { 'content-type': 'application/json' },
      })
    }

    return handler(request)
  }
}
