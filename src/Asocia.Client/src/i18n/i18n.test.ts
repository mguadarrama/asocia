import { describe, expect, it, vi } from 'vitest'
import { waitFor } from '@testing-library/react'

import {
  i18n,
  initI18n,
  readStoredLanguage,
  setLanguage,
  storeLanguage,
} from '@/i18n'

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
})
