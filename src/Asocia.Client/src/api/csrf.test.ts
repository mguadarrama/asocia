import { describe, expect, it } from 'vitest'

import { api } from '@/api/client'
import {
  installFetch,
  inventedMe,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

describe('CSRF middleware', () => {
  it('adds the token to POST and does not ask for it on GET', async () => {
    const fetchMock = installFetch(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/settings/public') {
        return jsonResponse({
          associationName: 'Club Inventado',
          shortName: null,
          defaultCulture: 'es',
          hasLogo: false,
        })
      }
      if (path === '/api/v1/auth/csrf') {
        return jsonResponse({ token: 'invented-csrf' })
      }
      if (path === '/api/v1/auth/verify') {
        return jsonResponse(inventedMe)
      }

      return problemResponse(404, 'not_found')
    })

    await api.GET('/api/v1/settings/public')
    expect(requestsTo(fetchMock, '/api/v1/auth/csrf')).toHaveLength(0)

    await api.POST('/api/v1/auth/verify', { body: { token: 'invented-token' } })

    const posts = requestsTo(fetchMock, '/api/v1/auth/verify')
    expect(posts).toHaveLength(1)
    expect(posts[0].headers.get('X-XSRF-TOKEN')).toBe('invented-csrf')
    expect(requestsTo(fetchMock, '/api/v1/auth/csrf')).toHaveLength(1)
  })

  it('asks for a new token and retries once when the answer is csrf.invalid', async () => {
    let csrfCalls = 0
    let verifyCalls = 0

    const fetchMock = installFetch(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/auth/csrf') {
        csrfCalls += 1
        return jsonResponse({ token: csrfCalls === 1 ? 'first-token' : 'second-token' })
      }
      if (path === '/api/v1/auth/verify') {
        verifyCalls += 1
        return verifyCalls === 1
          ? problemResponse(400, 'csrf.invalid')
          : jsonResponse(inventedMe)
      }

      return problemResponse(404, 'not_found')
    })

    const { data } = await api.POST('/api/v1/auth/verify', { body: { token: 'invented-token' } })

    expect(data).toEqual(inventedMe)
    expect(requestsTo(fetchMock, '/api/v1/auth/csrf')).toHaveLength(2)

    const posts = requestsTo(fetchMock, '/api/v1/auth/verify')
    expect(posts).toHaveLength(2)
    expect(posts[0].headers.get('X-XSRF-TOKEN')).toBe('first-token')
    expect(posts[1].headers.get('X-XSRF-TOKEN')).toBe('second-token')
  })
})
