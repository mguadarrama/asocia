import { afterEach, describe, expect, it, vi } from 'vitest'

import { api, setUnauthorizedHandler } from './client'

describe('sessionMiddleware', () => {
  afterEach(() => {
    setUnauthorizedHandler(null)
    vi.unstubAllGlobals()
    window.history.replaceState(null, '', '/')
  })

  async function requestMeFrom(pathname: string) {
    const handler = vi.fn()
    window.history.replaceState(null, '', pathname)
    setUnauthorizedHandler(handler)
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => new Response('{}', { status: 401 })),
    )
    await api.GET('/api/v1/me')
    return handler
  }

  it.each(['/app/login', '/app/privacy', '/app/auth/verify'])(
    'un 401 no saca de la pantalla pública %s',
    async (pathname) => {
      expect(await requestMeFrom(pathname)).not.toHaveBeenCalled()
    },
  )

  it.each(['/app/my-fees', '/app/privacy-settings'])(
    'un 401 en %s lleva al login y recuerda la pantalla',
    async (pathname) => {
      expect(await requestMeFrom(pathname)).toHaveBeenCalledWith(pathname.replace('/app', ''))
    },
  )
})
