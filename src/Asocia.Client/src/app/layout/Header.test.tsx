import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router'

import { i18n } from '@/i18n'
import { Header } from '@/app/layout/Header'
import { renderWithProviders } from '@/test/render'
import {
  installFetch,
  inventedMe,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

/** El primer cierre de sesión falla; el segundo funciona. */
function mockLogoutApi() {
  let logoutCalls = 0

  return installFetch(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/me') {
      return jsonResponse(inventedMe)
    }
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
    if (path === '/api/v1/auth/logout') {
      logoutCalls += 1
      return logoutCalls === 1
        ? problemResponse(500, 'internal.error')
        : new Response(null, { status: 204 })
    }

    return problemResponse(404, 'not_found')
  })
}

describe('Header', () => {
  it('no aparenta haber salido si falla el cierre de sesión y deja reintentar', async () => {
    const fetchMock = mockLogoutApi()
    const user = userEvent.setup()

    await renderWithProviders(
      <Routes>
        <Route path="/" element={<Header />} />
        <Route path="/login" element={<div>login-page</div>} />
      </Routes>,
    )

    const logout = await screen.findByRole('button', {
      name: i18n.t('Logout_Submit', { ns: 'auth' }),
    })

    await user.click(logout)

    expect(
      await screen.findByText(i18n.t('Logout_Error', { ns: 'auth' })),
    ).toBeInTheDocument()
    expect(screen.queryByText('login-page')).not.toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/auth/logout')).toHaveLength(1)

    await user.click(logout)

    expect(await screen.findByText('login-page')).toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/auth/logout')).toHaveLength(2)
  })
})
