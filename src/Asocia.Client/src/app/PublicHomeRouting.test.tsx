import { beforeEach, describe, expect, it, vi } from 'vitest'
import { screen } from '@testing-library/react'

// Se sustituye solo el registro del manejador: el cliente de la API sigue
// siendo el real, pero el test puede comprobar si la portada lo registra.
vi.mock('@/api/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/api/client')>()
  return { ...actual, setUnauthorizedHandler: vi.fn() }
})

import { setUnauthorizedHandler } from '@/api/client'
import { App } from '@/App'
import { renderWithProviders } from '@/test/render'
import { installFetch, jsonResponse, problemResponse } from '@/test/fetch'

function mockApi() {
  return installFetch((request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/public/home') {
      return jsonResponse({
        associationName: 'Associació Inventada',
        shortName: 'Inventada',
        hasLogo: false,
        presentation: 'Text de presentació inventat.',
        contactEmail: 'contacte@example.org',
        phone: null,
        address: null,
      })
    }

    if (path === '/api/v1/me') {
      return problemResponse(401, 'auth.required')
    }

    return problemResponse(404, 'not_found')
  })
}

describe('App según la entrada', () => {
  beforeEach(() => {
    vi.mocked(setUnauthorizedHandler).mockClear()
  })

  it('en la portada pública no registra el manejador de 401', async () => {
    mockApi()

    await renderWithProviders(<App publicHome />, { route: '/' })

    expect(
      await screen.findByRole('heading', { name: 'Associació Inventada' }),
    ).toBeInTheDocument()
    // Lo único que hace es limpiar el manejador: un 401 de /me en la
    // portada significa «no ha entrado», no «vuelve al login».
    expect(setUnauthorizedHandler).not.toHaveBeenCalledWith(expect.any(Function))
    expect(setUnauthorizedHandler).toHaveBeenCalledWith(null)
  })

  it('en la intranet sí registra el manejador de 401', async () => {
    mockApi()

    await renderWithProviders(<App />, { route: '/login' })

    expect(setUnauthorizedHandler).toHaveBeenCalled()
  })
})
