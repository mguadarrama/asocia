import createClient, { type Middleware } from 'openapi-fetch'

import { CSRF_PATH, getCsrfToken, isMutatingMethod, resetCsrfToken } from './csrf'
import type { paths } from './schema'

export function apiBaseUrl(): string {
  return typeof window === 'undefined' ? '' : window.location.origin
}

let unauthorizedHandler: ((returnTo: string) => void) | null = null

/** La app registra qué hacer cuando una petición autenticada devuelve 401. */
export function setUnauthorizedHandler(handler: ((returnTo: string) => void) | null): void {
  unauthorizedHandler = handler
}

function pathOf(url: string): string {
  try {
    return new URL(url, apiBaseUrl() || 'http://localhost').pathname
  } catch {
    return url
  }
}

function isAnonymousAuthPath(path: string): boolean {
  return (
    path === CSRF_PATH ||
    path === '/api/v1/auth/login-link' ||
    path === '/api/v1/auth/verify'
  )
}

/**
 * Pantallas de la app que se ven sin sesión. Un 401 que llega tarde (el `/me`
 * que pidió el login antes de pulsar «Privacidad») no puede sacar de ellas.
 */
function isPublicAppPath(pathname: string): boolean {
  return ['/app/login', '/app/privacy', '/app/auth/verify'].some(
    (path) => pathname === path || pathname.startsWith(`${path}/`),
  )
}

const bodyCache = new WeakMap<Request, string>()

/**
 * Añade X-XSRF-TOKEN a las peticiones que cambian datos. Si el servidor
 * contesta `csrf.invalid`, pide un token nuevo y repite la petición una sola
 * vez.
 */
export const csrfMiddleware: Middleware = {
  async onRequest({ request }) {
    const path = pathOf(request.url)
    if (!isMutatingMethod(request.method) || path === CSRF_PATH) {
      return request
    }

    const contentType = request.headers.get('content-type') ?? ''
    if (contentType.includes('application/json')) {
      // El cuerpo se consume al enviar: se guarda para poder repetir la petición.
      bodyCache.set(request, await request.clone().text())
    } else if (request.body === null) {
      bodyCache.set(request, '')
    }

    request.headers.set('X-XSRF-TOKEN', await getCsrfToken())
    return request
  },

  async onResponse({ request, response }) {
    if (!isMutatingMethod(request.method) || response.status !== 400) {
      return response
    }

    const problem = (await response
      .clone()
      .json()
      .catch(() => null)) as { code?: string } | null

    if (problem?.code !== 'csrf.invalid') {
      return response
    }

    const body = bodyCache.get(request)
    if (body === undefined) {
      return response
    }

    resetCsrfToken()
    const freshToken = await getCsrfToken()
    const headers = new Headers(request.headers)
    headers.set('X-XSRF-TOKEN', freshToken)

    return fetch(request.url, {
      method: request.method,
      headers,
      body,
      credentials: request.credentials,
      redirect: request.redirect,
    })
  },
}

/** Si una petición con sesión devuelve 401, se vuelve al login. */
export const sessionMiddleware: Middleware = {
  onResponse({ request, response }) {
    if (response.status !== 401 || !unauthorizedHandler) {
      return response
    }

    const path = pathOf(request.url)
    if (isAnonymousAuthPath(path) || path === '/api/v1/auth/logout') {
      return response
    }

    if (typeof window !== 'undefined' && isPublicAppPath(window.location.pathname)) {
      return response
    }

    const returnTo =
      typeof window === 'undefined' ? '/' : window.location.pathname.replace(/^\/app/, '')

    unauthorizedHandler(returnTo)
    return response
  },
}

// openapi-fetch guarda la función fetch al crear el cliente; esta indirección
// permite sustituirla en los tests con vi.stubGlobal.
const runtimeFetch: typeof globalThis.fetch = (input, init) => globalThis.fetch(input, init)

export const api = createClient<paths>({
  baseUrl: apiBaseUrl(),
  credentials: 'same-origin',
  headers: { Accept: 'application/json' },
  fetch: runtimeFetch,
})

api.use(csrfMiddleware, sessionMiddleware)
