import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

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
// pedido y, si falta, el otro; aquí se simula esa respuesta. El email y el
// teléfono ya no viajan con la portada: solo salen del POST de revelar.
function mockPublicHome(options?: {
  loggedIn?: boolean
  fail?: boolean
  revealRateLimited?: boolean
}) {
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
        hasContactEmail: true,
        hasPhone: true,
        address: 'Carrer Inventat 1',
      })
    }

    if (url.pathname === '/api/v1/public/contact/reveal' && request.method === 'POST') {
      return options?.revealRateLimited
        ? problemResponse(429, 'public.rate_limited')
        : jsonResponse({ email: 'contacte@example.org', phone: '600000000' })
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
  it('no enseña el contacto hasta pulsar el botón', async () => {
    const fetchMock = mockPublicHome()
    const user = userEvent.setup()

    await renderWithProviders(<PublicHomePage />, { route: '/' })

    expect(
      await screen.findByRole('heading', { name: 'Associació Inventada' }),
    ).toBeInTheDocument()
    expect(screen.getByText(/Primera línea inventada/)).toBeInTheDocument()
    expect(screen.getByText('Carrer Inventat 1')).toBeInTheDocument()

    // Ni el email ni el teléfono están en la página antes de pulsar.
    expect(screen.queryByText('contacte@example.org')).not.toBeInTheDocument()
    expect(screen.queryByText('600000000')).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: t('Public_Contact_Show') }))

    const emailLink = await screen.findByRole('link', { name: 'contacte@example.org' })
    expect(emailLink).toHaveAttribute('href', 'mailto:contacte@example.org')
    expect(screen.getByRole('link', { name: '600000000' })).toHaveAttribute(
      'href',
      'tel:600000000',
    )

    // El botón desaparece cuando ya se ven los datos.
    expect(
      screen.queryByRole('button', { name: t('Public_Contact_Show') }),
    ).not.toBeInTheDocument()

    const reveals = requestsTo(fetchMock, '/api/v1/public/contact/reveal')
    expect(reveals).toHaveLength(1)
    expect(reveals[0].method).toBe('POST')
  })

  it('avisa cuando el servidor limita las peticiones', async () => {
    mockPublicHome({ revealRateLimited: true })
    const user = userEvent.setup()

    await renderWithProviders(<PublicHomePage />, { route: '/' })

    await user.click(await screen.findByRole('button', { name: t('Public_Contact_Show') }))

    expect(await screen.findByText(t('Public_Contact_RateLimited'))).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'contacte@example.org' })).not.toBeInTheDocument()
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
