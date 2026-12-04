import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { PrivacyNoticePage } from '@/features/privacy/PrivacyNoticePage'
import { installFetch, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'
import { renderWithProviders } from '@/test/render'

function mockPrivacyApi() {
  return installFetch(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/privacy-notice') {
      return jsonResponse({
        associationName: 'Asociación Inventada',
        contactEmail: 'privacidad@example.org',
        paragraphs: ['Primer párrafo inventado.', 'Segundo párrafo inventado.'],
      })
    }
    if (path === '/api/v1/settings/public') {
      return jsonResponse({
        associationName: 'Asociación Inventada',
        shortName: null,
        defaultCulture: 'es',
        hasLogo: false,
      })
    }

    return problemResponse(404, 'not_found')
  })
}

describe('PrivacyNoticePage', () => {
  it('muestra el aviso y el email de contacto sin pedir sesión', async () => {
    const fetchMock = mockPrivacyApi()

    await renderWithProviders(<PrivacyNoticePage />, { route: '/privacy' })

    expect(
      await screen.findByRole('heading', {
        name: i18n.t('Privacy_Title', { ns: 'privacy' }),
      }),
    ).toBeInTheDocument()
    expect(await screen.findByText('Primer párrafo inventado.')).toBeInTheDocument()
    expect(screen.getByText('Segundo párrafo inventado.')).toBeInTheDocument()
    expect(
      screen.getByRole('link', { name: 'privacidad@example.org' }),
    ).toHaveAttribute('href', 'mailto:privacidad@example.org')
    expect(
      screen.getByRole('link', { name: i18n.t('Footer_Privacy') }),
    ).toHaveAttribute('href', '/privacy')

    expect(requestsTo(fetchMock, '/api/v1/me')).toHaveLength(0)
  })

  it('pide el aviso en el idioma de la interfaz', async () => {
    const fetchMock = mockPrivacyApi()

    await renderWithProviders(<PrivacyNoticePage />, { route: '/privacy', language: 'ca' })

    const request = requestsTo(fetchMock, '/api/v1/privacy-notice')[0]
    expect(new URL(request.url).searchParams.get('culture')).toBe('ca')
  })

  it('pinta el texto guardado como texto, no como HTML', async () => {
    installFetch(async (request) => {
      const path = new URL(request.url).pathname
      if (path === '/api/v1/privacy-notice') {
        return jsonResponse({
          associationName: 'Asociación Inventada',
          contactEmail: null,
          paragraphs: [
            "<script>alert('inventado')</script>",
            'Texto con <b>negrita</b>.',
          ],
        })
      }
      if (path === '/api/v1/settings/public') {
        return jsonResponse({
          associationName: 'Asociación Inventada',
          shortName: null,
          defaultCulture: 'es',
          hasLogo: false,
        })
      }
      return problemResponse(404, 'not_found')
    })

    const { container } = await renderWithProviders(<PrivacyNoticePage />, {
      route: '/privacy',
    })

    expect(
      await screen.findByText("<script>alert('inventado')</script>"),
    ).toBeInTheDocument()
    expect(screen.getByText('Texto con <b>negrita</b>.')).toBeInTheDocument()
    expect(container.querySelector('script')).toBeNull()
    expect(container.querySelector('b')).toBeNull()
  })

  it('enseña un aviso de error con reintento si la API falla', async () => {
    let failing = true
    const user = userEvent.setup()
    installFetch(async (request) => {
      const path = new URL(request.url).pathname
      if (path === '/api/v1/privacy-notice') {
        return failing
          ? problemResponse(500, 'internal.error')
          : jsonResponse({
              associationName: 'Asociación Inventada',
              contactEmail: null,
              paragraphs: ['Aviso recuperado.'],
            })
      }
      if (path === '/api/v1/settings/public') {
        return jsonResponse({
          associationName: 'Asociación Inventada',
          shortName: null,
          defaultCulture: 'es',
          hasLogo: false,
        })
      }
      return problemResponse(404, 'not_found')
    })

    await renderWithProviders(<PrivacyNoticePage />, { route: '/privacy' })

    expect(
      await screen.findByText(i18n.t('errors.network'), undefined, { timeout: 3_000 }),
    ).toBeInTheDocument()

    failing = false
    await user.click(screen.getByRole('button', { name: i18n.t('Common_Retry') }))

    expect(await screen.findByText('Aviso recuperado.')).toBeInTheDocument()
  })
})
