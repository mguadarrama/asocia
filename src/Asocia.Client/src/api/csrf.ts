/**
 * Token antiforgery de la API.
 *
 * Vive solo en memoria: nunca en localStorage ni en una cookie accesible desde
 * JavaScript. Se pide a GET /api/v1/auth/csrf y se reutiliza hasta que el
 * servidor lo rechaza con `csrf.invalid`.
 */
export const CSRF_PATH = '/api/v1/auth/csrf'

const MUTATING_METHODS = new Set(['POST', 'PUT', 'PATCH', 'DELETE'])

let token: string | null = null
let pending: Promise<string> | null = null

export function isMutatingMethod(method: string): boolean {
  return MUTATING_METHODS.has(method.toUpperCase())
}

function csrfUrl(): string {
  return typeof window === 'undefined'
    ? CSRF_PATH
    : new URL(CSRF_PATH, window.location.origin).toString()
}

export async function fetchCsrfToken(): Promise<string> {
  const response = await fetch(csrfUrl(), {
    method: 'GET',
    credentials: 'same-origin',
    headers: { Accept: 'application/json' },
  })

  if (!response.ok) {
    throw new Error(`csrf_unavailable_${response.status}`)
  }

  const body = (await response.json()) as { token?: string }
  if (!body.token) {
    throw new Error('csrf_missing_token')
  }

  return body.token
}

export function getCsrfToken(): Promise<string> {
  if (token) {
    return Promise.resolve(token)
  }

  if (!pending) {
    pending = fetchCsrfToken()
      .then((value) => {
        token = value
        return value
      })
      .finally(() => {
        pending = null
      })
  }

  return pending
}

export function resetCsrfToken(): void {
  token = null
  pending = null
}
