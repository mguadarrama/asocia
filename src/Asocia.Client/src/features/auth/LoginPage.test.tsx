import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useLocation } from 'react-router'

import { i18n } from '@/i18n'
import { LoginPage } from '@/features/auth/LoginPage'
import { renderWithProviders } from '@/test/render'
import { installFetch, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function LocationEcho() {
  const location = useLocation()
  return <output data-testid="location">{location.search}</output>
}

function mockLoginApi(loginStatus: 'accepted' | 'rate_limited') {
  return installFetch(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/me') {
      return problemResponse(401, 'auth.required')
    }
    if (path === '/api/v1/auth/csrf') {
      return jsonResponse({ token: 'invented-csrf' })
    }
    if (path === '/api/v1/auth/login-link') {
      return loginStatus === 'accepted'
        ? new Response(null, { status: 202 })
        : problemResponse(429, 'auth.rate_limited')
    }

    return problemResponse(404, 'not_found')
  })
}

describe('LoginPage', () => {
  it('shows the same message whatever email is entered', async () => {
    const fetchMock = mockLoginApi('accepted')
    const user = userEvent.setup()

    await renderWithProviders(<LoginPage />)

    const email = screen.getByLabelText(i18n.t('Login_Email', { ns: 'auth' }))
    const submit = screen.getByRole('button', { name: i18n.t('Login_Submit', { ns: 'auth' }) })

    await user.type(email, 'socia1@example.org')
    await user.click(submit)

    const message = await screen.findByText(i18n.t('Login_Sent', { ns: 'auth' }))
    expect(message).toBeInTheDocument()

    await user.clear(email)
    await user.type(email, 'desconocido@example.org')
    await user.click(submit)

    expect(await screen.findByText(i18n.t('Login_Sent', { ns: 'auth' }))).toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/auth/login-link')).toHaveLength(2)
  })

  it('asks to wait when the rate limit answers 429', async () => {
    mockLoginApi('rate_limited')
    const user = userEvent.setup()

    await renderWithProviders(<LoginPage />)

    await user.type(screen.getByLabelText(i18n.t('Login_Email', { ns: 'auth' })), 'socia1@example.org')
    await user.click(screen.getByRole('button', { name: i18n.t('Login_Submit', { ns: 'auth' }) }))

    expect(await screen.findByText(i18n.t('Login_RateLimited', { ns: 'auth' }))).toBeInTheDocument()
    expect(screen.queryByText(i18n.t('Login_Sent', { ns: 'auth' }))).not.toBeInTheDocument()
  })

  it('enlaza el aviso de privacidad público', async () => {
    mockLoginApi('accepted')

    await renderWithProviders(<LoginPage />)

    expect(screen.getByRole('link', { name: i18n.t('Footer_Privacy') })).toHaveAttribute(
      'href',
      '/privacy',
    )
  })

  it('rellena el email del enlace de la invitación y lo quita de la URL', async () => {
    mockLoginApi('accepted')

    await renderWithProviders(
      <>
        <LoginPage />
        <LocationEcho />
      </>,
      { route: '/login?email=invitada%40example.org', strict: true },
    )

    expect(screen.getByLabelText(i18n.t('Login_Email', { ns: 'auth' }))).toHaveValue(
      'invitada@example.org',
    )

    await waitFor(() => expect(screen.getByTestId('location').textContent).toBe(''))
  })
})
