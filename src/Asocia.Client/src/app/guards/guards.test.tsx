import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'
import { Route, Routes, useLocation } from 'react-router'

import { RequireAuth } from '@/app/guards/RequireAuth'
import { RequireRole } from '@/app/guards/RequireRole'
import { renderWithProviders } from '@/test/render'
import { installFetch, inventedMe, jsonResponse, problemResponse } from '@/test/fetch'

function LoginStub() {
  const location = useLocation()
  return <div>login-page {location.search}</div>
}

function mockMe(authenticated: boolean, roles?: string[]) {
  return installFetch(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/me') {
      if (!authenticated) {
        return problemResponse(401, 'auth.required')
      }
      return jsonResponse({ ...inventedMe, roles: roles ?? inventedMe.roles })
    }

    return problemResponse(404, 'not_found')
  })
}

describe('RequireAuth', () => {
  it('sends the visitor to the login with the return path', async () => {
    mockMe(false)

    await renderWithProviders(
      <Routes>
        <Route path="/login" element={<LoginStub />} />
        <Route
          path="/members"
          element={
            <RequireAuth>
              <div>private-page</div>
            </RequireAuth>
          }
        />
      </Routes>,
      { route: '/members' },
    )

    expect(await screen.findByText(/login-page/)).toBeInTheDocument()
    expect(screen.getByText(/returnTo=%2Fmembers/)).toBeInTheDocument()
    expect(screen.queryByText('private-page')).not.toBeInTheDocument()
  })

  it('shows the content when there is a session', async () => {
    mockMe(true)

    await renderWithProviders(
      <Routes>
        <Route
          path="/"
          element={
            <RequireAuth>
              <div>private-page</div>
            </RequireAuth>
          }
        />
      </Routes>,
    )

    expect(await screen.findByText('private-page')).toBeInTheDocument()
  })
})

describe('RequireRole', () => {
  it('sends to the forbidden page when the role is missing', async () => {
    mockMe(true, ['Secretary'])

    await renderWithProviders(
      <Routes>
        <Route
          path="/"
          element={
            <RequireRole roles={['Treasurer']}>
              <div>treasury-page</div>
            </RequireRole>
          }
        />
        <Route path="/forbidden" element={<div>forbidden-page</div>} />
      </Routes>,
    )

    expect(await screen.findByText('forbidden-page')).toBeInTheDocument()
    expect(screen.queryByText('treasury-page')).not.toBeInTheDocument()
  })

  it('no lleva a la ruta de vuelta los filtros con datos personales', async () => {
    mockMe(false)

    await renderWithProviders(
      <Routes>
        <Route path="/login" element={<LoginStub />} />
        <Route
          path="/members"
          element={
            <RequireRole roles={['Secretary']}>
              <div>private-page</div>
            </RequireRole>
          }
        />
      </Routes>,
      { route: '/members?search=Marta%20Puig&status=active' },
    )

    expect(await screen.findByText(/returnTo=%2Fmembers$/)).toBeInTheDocument()
    expect(screen.queryByText(/search/)).not.toBeInTheDocument()
  })

  it('shows the content when one of the roles matches', async () => {
    mockMe(true, ['Treasurer'])

    await renderWithProviders(
      <Routes>
        <Route
          path="/"
          element={
            <RequireRole roles={['Treasurer', 'Admin']}>
              <div>treasury-page</div>
            </RequireRole>
          }
        />
      </Routes>,
    )

    expect(await screen.findByText('treasury-page')).toBeInTheDocument()
  })
})
