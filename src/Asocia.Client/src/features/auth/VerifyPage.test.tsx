import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router'

import { i18n } from '@/i18n'
import { VerifyPage } from '@/features/auth/VerifyPage'
import { renderWithProviders } from '@/test/render'
import {
  installFetch,
  inventedMe,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

function mockVerifyApi(valid: boolean) {
  return installFetch(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/me') {
      return problemResponse(401, 'auth.required')
    }
    if (path === '/api/v1/auth/csrf') {
      return jsonResponse({ token: 'invented-csrf' })
    }
    if (path === '/api/v1/auth/verify') {
      return valid ? jsonResponse(inventedMe) : problemResponse(400, 'auth.link_invalid')
    }

    return problemResponse(404, 'not_found')
  })
}

function verifyRoutes() {
  return (
    <Routes>
      <Route path="/auth/verify" element={<VerifyPage />} />
      <Route path="/" element={<div>home-page</div>} />
    </Routes>
  )
}

describe('VerifyPage', () => {
  it('removes the token from the URL and does not post until the button is pressed', async () => {
    window.history.replaceState({}, '', '/app/auth/verify?token=invented-token')
    const fetchMock = mockVerifyApi(true)
    const user = userEvent.setup()

    await renderWithProviders(verifyRoutes(), { route: '/auth/verify' })

    await waitFor(() => expect(window.location.search).not.toContain('token'))

    const button = screen.getByRole('button', { name: i18n.t('Verify_Submit', { ns: 'auth' }) })
    expect(requestsTo(fetchMock, '/api/v1/auth/verify')).toHaveLength(0)

    await user.click(button)

    expect(await screen.findByText('home-page')).toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/auth/verify')).toHaveLength(1)
  })

  it('keeps the Entrar button when StrictMode runs the effect twice', async () => {
    window.history.replaceState({}, '', '/app/auth/verify?token=strict-mode-token')
    mockVerifyApi(true)

    await renderWithProviders(verifyRoutes(), { route: '/auth/verify', strict: true })

    expect(
      await screen.findByRole('button', { name: i18n.t('Verify_Submit', { ns: 'auth' }) }),
    ).toBeInTheDocument()
    await waitFor(() => expect(window.location.search).not.toContain('token'))
  })

  it('explains that the link is no longer valid and offers another one', async () => {
    window.history.replaceState({}, '', '/app/auth/verify?token=spent-token')
    mockVerifyApi(false)
    const user = userEvent.setup()

    await renderWithProviders(verifyRoutes(), { route: '/auth/verify' })
    await user.click(screen.getByRole('button', { name: i18n.t('Verify_Submit', { ns: 'auth' }) }))

    expect(
      await screen.findByText(i18n.t('Verify_Invalid_Title', { ns: 'auth' })),
    ).toBeInTheDocument()
    expect(screen.getByRole('link', { name: i18n.t('Verify_NewLink', { ns: 'auth' }) })).toHaveAttribute(
      'href',
      '/login',
    )
  })
})
