import i18n from 'i18next'
import { initReactI18next } from 'react-i18next'

import { loadPublicSettings } from '@/api/settings'

export const LANGUAGES = ['es', 'ca'] as const
export type Language = (typeof LANGUAGES)[number]

export const DEFAULT_LANGUAGE: Language = 'es'
export const LANGUAGE_STORAGE_KEY = 'asocia.language'

type LocaleModule = { default: Record<string, unknown> }
type Resources = Record<Language, Record<string, Record<string, unknown>>>

function isLanguage(value: unknown): value is Language {
  return value === 'es' || value === 'ca'
}

/** Todos los ficheros de src/locales/<idioma>/<namespace>.json se cargan solos. */
function buildResources(): Resources {
  const files = import.meta.glob<LocaleModule>('../locales/*/*.json', { eager: true })
  const resources: Resources = { es: {}, ca: {} }

  for (const [path, module] of Object.entries(files)) {
    const match = path.match(/locales\/(es|ca)\/([^/]+)\.json$/)
    if (!match) {
      continue
    }
    resources[match[1] as Language][match[2]] = module.default
  }

  return resources
}

/** Idioma elegido por la persona; nunca debe romper la app si falla. */
export function readStoredLanguage(): Language | null {
  try {
    const value = window.localStorage.getItem(LANGUAGE_STORAGE_KEY)
    return isLanguage(value) ? value : null
  } catch {
    return null
  }
}

export function storeLanguage(language: Language): void {
  try {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, language)
  } catch {
    // Sin localStorage (modo privado, permisos): se queda solo en memoria.
  }
}

export function applyDocumentLanguage(language: Language): void {
  if (typeof document !== 'undefined') {
    document.documentElement.lang = language
  }
}

export function setLanguage(language: Language): void {
  storeLanguage(language)
  applyDocumentLanguage(language)
  void i18n.changeLanguage(language)
}

async function resolveInitialLanguage(lookupSettings: boolean): Promise<Language> {
  const stored = readStoredLanguage()
  if (stored) {
    return stored
  }

  if (!lookupSettings) {
    return DEFAULT_LANGUAGE
  }

  const settings = await loadPublicSettings()
  return settings?.defaultCulture === 'ca' ? 'ca' : DEFAULT_LANGUAGE
}

export type InitI18nOptions = {
  language?: Language
  lookupSettings?: boolean
}

export async function initI18n(options: InitI18nOptions = {}) {
  const language = options.language ?? (await resolveInitialLanguage(options.lookupSettings ?? true))

  if (!i18n.isInitialized) {
    await i18n.use(initReactI18next).init({
      resources: buildResources(),
      lng: language,
      fallbackLng: DEFAULT_LANGUAGE,
      supportedLngs: [...LANGUAGES],
      ns: ['common'],
      defaultNS: 'common',
      interpolation: { escapeValue: false },
      returnNull: false,
    })
  } else {
    await i18n.changeLanguage(language)
  }

  applyDocumentLanguage(language)
  return i18n
}

export { i18n }
