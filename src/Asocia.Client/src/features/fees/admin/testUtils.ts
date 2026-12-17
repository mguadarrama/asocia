import { CSRF_PATH } from '@/api/csrf'
import type { Role } from '@/api/me'
import type {
  FeeChargeResponse,
  FeeTypeResponse,
  FeeTypeSummaryResponse,
} from '@/features/fees/admin/api'
import { formatMoney } from '@/features/fees/format'
import { installFetch, inventedMe, jsonResponse, type FetchHandler } from '@/test/fetch'

// Radix Checkbox mide su tamaño con ResizeObserver y jsdom no lo trae.
if (typeof globalThis.ResizeObserver === 'undefined') {
  globalThis.ResizeObserver = class ResizeObserverStub {
    observe() {}
    unobserve() {}
    disconnect() {}
  }
}

/** Una petición que llegó a la API simulada, con el cuerpo ya leído. */
export type RecordedRequest = {
  method: string
  path: string
  search: string
  body: unknown
}

/**
 * Sustituye fetch y contesta el CSRF (cualquier POST, PUT o DELETE lo pide
 * antes). Guarda cada petición con su cuerpo para poder comprobarla.
 */
export function installFeesApi(handler: FetchHandler, roles: Role[] = ['Treasurer']) {
  const requests: RecordedRequest[] = []

  const fetchMock = installFetch(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === CSRF_PATH) {
      return jsonResponse({ token: 'invented-csrf' })
    }

    if (url.pathname === '/api/v1/me') {
      return jsonResponse({ ...inventedMe, roles })
    }

    let body: unknown = null
    if (request.method !== 'GET' && request.method !== 'HEAD') {
      body = await request
        .clone()
        .json()
        .catch(() => null)
    }

    requests.push({
      method: request.method,
      path: url.pathname,
      search: url.search,
      body,
    })

    return handler(request)
  })

  return { fetchMock, requests }
}

/** Importe con el espacio duro de Intl convertido en espacio normal. */
export function money(value: number, language: string): string {
  return formatMoney(value, language).replace(/\u00a0/g, ' ')
}

/** ProblemDetails con errores por campo, como responde `validation.failed`. */
export function validationProblem(errors: Record<string, string[]>): Response {
  return new Response(JSON.stringify({ status: 400, code: 'validation.failed', errors }), {
    status: 400,
    headers: { 'content-type': 'application/problem+json' },
  })
}

export const inventedFeeTypes: FeeTypeSummaryResponse[] = [
  {
    id: 1,
    name: 'Cuota mensual',
    kind: 'Periodic',
    period: 'Monthly',
    defaultAmount: 15,
    isActive: true,
  },
  {
    id: 2,
    name: 'Cuota anual',
    kind: 'Periodic',
    period: 'Annual',
    defaultAmount: 90,
    isActive: false,
  },
  {
    id: 3,
    name: 'Cuota de entrada',
    kind: 'Entry',
    period: 'None',
    defaultAmount: 30,
    isActive: true,
  },
]

export const inventedFeeType: FeeTypeResponse = {
  id: 1,
  name: 'Cuota mensual',
  kind: 'Periodic',
  period: 'Monthly',
  defaultAmount: 15,
  description: 'La cuota de cada mes',
  dueDay: 10,
  earlyPaymentDays: 5,
}

export function inventedCharge(overrides: Partial<FeeChargeResponse> = {}): FeeChargeResponse {
  return {
    id: 1,
    memberId: 3,
    memberNumber: 11,
    memberName: 'Marta Puig',
    feeTypeName: 'Cuota mensual',
    concept: '2026-03',
    periodStart: '2026-03-01',
    periodEnd: '2026-03-31',
    amount: 15,
    dueDate: '2026-03-31',
    cancelledAtUtc: null,
    cancelReason: null,
    paid: 4.5,
    pending: 10.5,
    status: 'PartiallyPaid',
    overdue: true,
    payments: [],
    receipt: null,
    ...overrides,
  }
}
