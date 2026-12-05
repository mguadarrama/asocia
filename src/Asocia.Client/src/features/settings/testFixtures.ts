import type { Role } from '@/api/me'
import { inventedMe, type FetchHandler } from '@/test/fetch'

import type {
  InboxStatus,
  Outbox,
  Privacy,
  Roles,
  Settings,
} from './api'

/** Datos inventados para las pantallas de Ajustes. */

export const inventedSettings: Settings = {
  name: 'Associació Cultural Camí de Riu',
  shortName: 'Camí de Riu',
  taxId: 'G00000000',
  contactEmail: 'contacte@example.org',
  entityKind: 'Association',
  defaultCulture: 'ca',
  timeZoneId: 'Europe/Madrid',
  anonymizeAfterYears: 5,
  hasLogo: true,
  publicHomeEnabled: true,
  publicPresentationEs: 'Texto de presentación inventado en castellano.',
  publicPresentationCa: 'Text de presentació inventat en català.',
  publicPhone: '600000000',
  publicAddress: 'Carrer Inventat 1',
  timeZones: [
    { id: 'Europe/Madrid', displayName: 'Europe/Madrid' },
    { id: 'Atlantic/Canary', displayName: 'Atlantic/Canary' },
  ],
}

export const inventedRoles: Roles = {
  members: [
    {
      memberId: 7,
      memberNumber: 12,
      fullName: 'Júlia Ferrer Casals',
      email: 'socia1@example.org',
      treasurer: false,
      secretary: true,
      president: false,
      admin: false,
    },
    {
      memberId: 8,
      memberNumber: 13,
      fullName: 'Pau Vidal Rius',
      email: 'soci2@example.org',
      treasurer: true,
      secretary: false,
      president: false,
      admin: false,
    },
  ],
  systemAccounts: [
    {
      memberId: 1,
      fullName: 'Marta Puig Soler',
      email: 'admin1@example.org',
      lastLoginAtUtc: '2026-11-20T09:30:00Z',
      isActive: true,
      isSelf: true,
    },
    {
      memberId: 2,
      fullName: 'Tècnic Suport',
      email: 'suport@example.org',
      lastLoginAtUtc: null,
      isActive: false,
      isSelf: false,
    },
  ],
}

export const inventedPrivacy: Privacy = {
  anonymizeAfterYears: 5,
  retentionConfigured: true,
  privacyNotice: 'Aviso de privacidad inventado para la prueba.',
  candidates: [
    {
      memberId: 21,
      memberNumber: 3,
      fullName: 'Antoni Serra Valls',
      leftOn: '2020-06-30',
      hasPendingCharges: true,
    },
    {
      memberId: 22,
      memberNumber: 4,
      fullName: 'Rosa Miralles Pou',
      leftOn: '2019-01-15',
      hasPendingCharges: false,
    },
  ],
}

export const inventedInboxStatus: InboxStatus = {
  enabled: true,
  state: 'Working',
  lastReadAtUtc: '2027-03-10T09:00:00Z',
  lastErrorCode: null,
  lastErrorAtUtc: null,
}

export const inventedOutbox: Outbox = {
  stats: {
    pending: 3,
    sentToday: 12,
    failed: 2,
    dailyLimit: 0,
  },
  failedMessages: [
    {
      id: 101,
      toAddress: 'socia1@example.org',
      subject: 'Convocatòria inventada',
      attempts: 3,
      lastError: 'smtp.rejected',
      createdAtUtc: '2026-11-30T18:05:00Z',
    },
    {
      id: 102,
      toAddress: 'soci2@example.org',
      subject: 'Avís inventat',
      attempts: 1,
      lastError: null,
      createdAtUtc: '2026-11-29T08:15:00Z',
    },
  ],
}

/** Respuesta ProblemDetails con errores por campo. */
export function validationResponse(errors: Record<string, string[]>): Response {
  return new Response(JSON.stringify({ status: 400, code: 'validation.failed', errors }), {
    status: 400,
    headers: { 'content-type': 'application/problem+json' },
  })
}

/** Respuesta ProblemDetails con un detalle plano (confirmation_mismatch). */
export function problemWithDetail(status: number, code: string, detail: string): Response {
  return new Response(JSON.stringify({ status, code, detail }), {
    status,
    headers: { 'content-type': 'application/problem+json' },
  })
}

/** Envuelve un manejador para no repetir el CSRF ni la sesión en cada test. */
export function withCsrf(handler: FetchHandler, roles: Role[] = ['Admin']): FetchHandler {
  return (request) => {
    const path = new URL(request.url).pathname
    if (path === '/api/v1/auth/csrf') {
      return new Response(JSON.stringify({ token: 'invented-csrf' }), {
        status: 200,
        headers: { 'content-type': 'application/json' },
      })
    }

    if (path === '/api/v1/me') {
      return new Response(
        JSON.stringify({ ...inventedMe, roles }),
        { status: 200, headers: { 'content-type': 'application/json' } },
      )
    }

    return handler(request)
  }
}
