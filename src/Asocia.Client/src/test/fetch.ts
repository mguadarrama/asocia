import { vi } from 'vitest'

import type { Me } from '@/api/me'

export type FetchHandler = (request: Request) => Response | Promise<Response>

/** Sustituye fetch por un manejador que recibe la Request ya construida. */
export function installFetch(handler: FetchHandler) {
  const mock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : new Request(input, init)
    return handler(request)
  })

  vi.stubGlobal('fetch', mock)
  return mock
}

export function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

export function problemResponse(status: number, code: string): Response {
  return new Response(JSON.stringify({ status, code }), {
    status,
    headers: { 'content-type': 'application/problem+json' },
  })
}

export function emptyResponse(status = 204): Response {
  return new Response(null, { status })
}

export const inventedMe: Me = {
  memberId: 1,
  displayName: 'Marta Puig',
  email: 'socia1@example.org',
  roles: ['Secretary'],
  isSystemAccount: false,
}

export function requestsTo(mock: ReturnType<typeof installFetch>, path: string): Request[] {
  return mock.mock.calls
    .map(([input, init]) => (input instanceof Request ? input : new Request(input, init)))
    .filter((request) => new URL(request.url).pathname === path)
}
