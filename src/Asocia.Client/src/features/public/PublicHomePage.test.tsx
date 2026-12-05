import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'

import { i18n } from '@/i18n'
import { PublicHomePage } from '@/features/public/PublicHomePage'
import { renderWithProviders } from '@/test/render'
import {
  installFetch,
  inventedMe,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'public', ...options })
}

// Datos inventados de la portada. El servidor devuelve el texto del idioma
// pedido y, si falta, el otro; aquí se simula esa respuesta.
function mockPublicHome(options?: { loggedIn?: boolean; fail?: boolean }) {
  return installFetch((request) => {
    const url = new URL(request.url)

    if (url.pathname === '/api/v1/public/home') {
      if (options?.fail) {
        return problemResponse(500, 'internal.error')
      }

      const catalan = url.searchParams.get('culture') === 'ca'
      return jsonResponse({
        associationName: 'Associació Inventada',
        shortName: 'Inventada',
        hasLogo: true,
        presentation: catalan
          ? 'Primera línia inventada.\nSegona línia inventada.'
          : 'Primera línea inventada.\nSegunda línea inventada.',
        contactEmail: 'contacte@example.org',
        phone: '600000000',
        address: 'Carrer Inventat 1',
      })
    }

    if (url.pathname === '/api/v1/me') {
      return options?.loggedIn
        ? jsonResponse(inventedMe)
        : problemResponse(401, 'auth.required')
    }

    return problemResponse(404, 'not_found')
  })
}

describe('PublicHomePage', () => {
  it('pinta nombre, texto, contacto y los enlaces públicos sin sesión', async () => {
    const fetchMock = mockPublicHome()

    await renderWithProviders(<PublicHomePage />, { route: '/' })

    expect(
      await screen.findByRole('heading', { name: 'Associació Inventada' }),
    ).toBeInTheDocument()
    expect(screen.getByText(/Primera línea inventada/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'contacte@example.org' })).toHaveAttribute(
      'href',
      'mailto:contacte@example.org',
    )
    expect(screen.getByRole('link', { name: '600000000' })).toHaveAttribute(
      'href',
      'tel:600000000',
    )
    expect(screen.getByText('Carrer Inventat 1')).toBeInTheDocument()

    // Sin sesión, «Acceso socios» lleva al login de la intranet; el aviso de
    // privacidad y el repositorio son enlaces públicos.
    expect(screen.getByRole('link', { name: t('Public_Access') })).toHaveAttribute(
      'href',
      '/app/login',
    )
    expect(
      screen.getByRole('link', { name: i18n.t('Footer_Privacy', { ns: 'common' }) }),
    ).toHaveAttribute('href', '/app/privacy')
    expect(screen.getByRole('link', { name: t('Public_Repository') })).toHaveAttribute(
      'href',
      'https://github.com/mguadarrama/asocia',
    )

    expect(
      new URL(requestsTo(fetchMock, '/api/v1/public/home')[0].url).searchParams.get('culture'),
    ).toBe('es')
  })

  it('con sesión lleva a la intranet', async () => {
    mockPublicHome({ loggedIn: true })

    await renderWithProviders(<PublicHomePage />, { route: '/' })

    await waitFor(() => {
      expect(screen.getByRole('link', { name: t('Public_Access') })).toHaveAttribute(
        'href',
        '/app',
      )
    })
  })

  it('pide el texto en catalán cuando la interfaz está en catalán', async () => {
    const fetchMock = mockPublicHome()

    await renderWithProviders(<PublicHomePage />, { route: '/', language: 'ca' })

    expect(await screen.findByText(/Primera línia inventada/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Accés socis' })).toBeInTheDocument()
    expect(
      new URL(requestsTo(fetchMock, '/api/v1/public/home')[0].url).searchParams.get('culture'),
    ).toBe('ca')
  })

  it('traduce el error y permite reintentar', async () => {
    mockPublicHome({ fail: true })

    await renderWithProviders(<PublicHomePage />, { route: '/' })

    expect(
      await screen.findByText(
        i18n.t('errors.network', { ns: 'common' }),
        {},
        { timeout: 5000 },
      ),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })
})
