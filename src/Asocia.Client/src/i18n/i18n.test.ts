import { describe, expect, it, vi } from 'vitest'
import { waitFor } from '@testing-library/react'

import {
  LANGUAGE_STORAGE_KEY,
  i18n,
  initI18n,
  readStoredLanguage,
  setLanguage,
  storeLanguage,
} from '@/i18n'
import { installFetch, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function mockPublicSettings(defaultCulture: 'es' | 'ca') {
  return installFetch(async (request) => {
    const path = new URL(request.url).pathname
    if (path === '/api/v1/settings/public') {
      return jsonResponse({
        associationName: 'Asociación Inventada',
        shortName: null,
        defaultCulture,
        hasLogo: false,
      })
    }
    return problemResponse(404, 'not_found')
  })
}

describe('language', () => {
  it('changes the language, the document lang and the stored preference', async () => {
    await initI18n({ language: 'es', lookupSettings: false })
    expect(i18n.t('Nav_Home')).toBe('Inicio')
    expect(document.documentElement.lang).toBe('es')

    setLanguage('ca')

    await waitFor(() => expect(i18n.language).toBe('ca'))
    expect(i18n.t('Nav_Home')).toBe('Inici')
    expect(document.documentElement.lang).toBe('ca')
    expect(window.localStorage.getItem('asocia.language')).toBe('ca')
  })

  it('survives a localStorage that throws', () => {
    const getItem = vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('storage_disabled')
    })
    expect(readStoredLanguage()).toBeNull()
    getItem.mockRestore()

    const setItem = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('storage_disabled')
    })
    expect(() => storeLanguage('ca')).not.toThrow()
    setItem.mockRestore()
  })

  // Sin preferencia guardada manda el idioma de la asociacion (el de
  // Ajustes), no el del navegador: el navegador no se consulta nunca.
  it('without a stored preference uses the association language, not the browser one', async () => {
    vi.spyOn(window.navigator, 'language', 'get').mockReturnValue('ca')
    const fetchMock = mockPublicSettings('es')

    await initI18n({ lookupSettings: true })

    await waitFor(() => expect(i18n.language).toBe('es'))
    expect(document.documentElement.lang).toBe('es')
    expect(requestsTo(fetchMock, '/api/v1/settings/public')).toHaveLength(1)
  })

  it('uses the association language even when the browser asks for the other one', async () => {
    vi.spyOn(window.navigator, 'language', 'get').mockReturnValue('es')
    mockPublicSettings('ca')

    await initI18n({ lookupSettings: true })

    await waitFor(() => expect(i18n.language).toBe('ca'))
    expect(document.documentElement.lang).toBe('ca')
  })

  // La preferencia guardada gana al idioma de la asociacion y evita la
  // consulta de ajustes al arrancar.
  it('a stored preference wins over the association language', async () => {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'ca')
    const fetchMock = mockPublicSettings('es')

    await initI18n({ lookupSettings: true })

    await waitFor(() => expect(i18n.language).toBe('ca'))
    expect(document.documentElement.lang).toBe('ca')
    expect(requestsTo(fetchMock, '/api/v1/settings/public')).toHaveLength(0)
  })
})
