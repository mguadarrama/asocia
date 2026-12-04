import { useTranslation } from 'react-i18next'
import { LanguagesIcon } from 'lucide-react'

import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuLabel,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { Button } from '@/components/ui/button'
import { LANGUAGES, setLanguage, type Language } from '@/i18n'

export const languageLabelKey: Record<Language, string> = {
  es: 'Language_Spanish',
  ca: 'Language_Catalan',
}

export function LanguageSwitcher() {
  const { t, i18n } = useTranslation()
  const current: Language = i18n.language === 'ca' ? 'ca' : 'es'

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="ghost" size="sm" aria-label={t('Language_Label')}>
          <LanguagesIcon />
          <span className="hidden sm:inline">{t(languageLabelKey[current])}</span>
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="min-w-44">
        <DropdownMenuLabel>{t('Language_Label')}</DropdownMenuLabel>
        <DropdownMenuSeparator />
        <DropdownMenuRadioGroup
          value={current}
          onValueChange={(value) => setLanguage(value as Language)}
        >
          {LANGUAGES.map((language) => (
            <DropdownMenuRadioItem key={language} value={language}>
              {t(languageLabelKey[language])}
            </DropdownMenuRadioItem>
          ))}
        </DropdownMenuRadioGroup>
      </DropdownMenuContent>
    </DropdownMenu>
  )
}
