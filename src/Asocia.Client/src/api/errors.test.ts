import { describe, expect, it } from 'vitest'

import { translateApiError, translateFieldError } from '@/api/errors'
import { i18n, initI18n } from '@/i18n'

describe('API error translation', () => {
  it('translates a known problem code', async () => {
    await initI18n({ language: 'es', lookupSettings: false })

    expect(translateApiError(i18n.t, { code: 'auth.link_invalid' })).toBe(
      i18n.t('errors.auth.link_invalid'),
    )
  })

  it('falls back to the generic message for an unknown code', async () => {
    await initI18n({ language: 'es', lookupSettings: false })

    expect(translateApiError(i18n.t, { code: 'unknown.code' })).toBe(i18n.t('errors.generic'))
    expect(translateApiError(i18n.t, null)).toBe(i18n.t('errors.generic'))
  })

  it('translates validation codes', async () => {
    await initI18n({ language: 'ca', lookupSettings: false })

    expect(translateFieldError(i18n.t, 'required')).toBe(
      i18n.t('errors.validation.required', { lng: 'ca' }),
    )
  })
})
