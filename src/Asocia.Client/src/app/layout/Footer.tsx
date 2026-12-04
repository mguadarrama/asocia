import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'

/** Pie comun de la app. Enlaza el aviso de privacidad publico. */
export function Footer() {
  const { t } = useTranslation()

  return (
    <footer className="border-t border-border">
      <div className="mx-auto flex w-full max-w-5xl flex-col gap-1 px-4 py-4 text-xs text-muted-foreground md:flex-row md:items-center md:justify-between md:px-6">
        <span>{t('Footer_Text')}</span>
        <Link
          to="/privacy"
          className="rounded-md underline-offset-4 outline-none hover:underline focus-visible:ring-[3px] focus-visible:ring-ring/50"
        >
          {t('Footer_Privacy')}
        </Link>
      </div>
    </footer>
  )
}
