import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'

import { usePublicSettings } from '@/api/settings'
import { Footer } from '@/app/layout/Footer'
import { LanguageSwitcher } from '@/app/layout/LanguageSwitcher'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { usePrivacyNotice } from '@/features/privacy/api'

/**
 * Aviso de privacidad publico: se puede leer sin sesion, igual que la
 * pagina Razor que sustituye. El texto llega del servidor (el que haya
 * guardado la asociacion o el de por defecto) y se pinta como texto, nunca
 * como HTML.
 */
export function PrivacyNoticePage() {
  const { t } = useTranslation(['privacy', 'common', 'auth'])
  const { data: settings } = usePublicSettings()
  const notice = usePrivacyNotice()

  return (
    <div className="flex min-h-svh flex-col bg-background">
      <header className="border-b border-border">
        <div className="mx-auto flex h-14 w-full max-w-3xl items-center gap-2 px-4 md:px-6">
          <Link
            to="/"
            className="min-w-0 flex-1 truncate text-base font-semibold outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50"
          >
            {settings?.associationName ?? t('common:App_Name')}
          </Link>
          <LanguageSwitcher />
          <Button asChild variant="ghost" size="sm">
            <Link to="/login">{t('auth:Login_Title')}</Link>
          </Button>
        </div>
      </header>

      <main className="mx-auto w-full max-w-3xl flex-1 px-4 py-8 md:px-6 md:py-12">
        <h1 className="text-2xl font-semibold tracking-tight">{t('privacy:Privacy_Title')}</h1>
        {notice.data ? (
          <p className="mt-1 text-sm text-muted-foreground">{notice.data.associationName}</p>
        ) : null}

        <div className="mt-6 flex flex-col gap-4 text-sm leading-relaxed">
          {notice.isPending ? (
            <div className="flex flex-col gap-2" aria-hidden="true">
              <span className="h-4 w-full animate-pulse rounded bg-muted" />
              <span className="h-4 w-5/6 animate-pulse rounded bg-muted" />
              <span className="h-4 w-4/6 animate-pulse rounded bg-muted" />
            </div>
          ) : null}

          {notice.isError ? (
            <Alert variant="destructive">
              <AlertDescription className="flex flex-col items-start gap-3">
                <span>{t('common:errors.network')}</span>
                <Button variant="outline" size="sm" onClick={() => void notice.refetch()}>
                  {t('common:Common_Retry')}
                </Button>
              </AlertDescription>
            </Alert>
          ) : null}

          {notice.data?.paragraphs.map((paragraph, index) => (
            <p key={index} className="whitespace-pre-line">
              {paragraph}
            </p>
          ))}

          {notice.data?.contactEmail ? (
            <p>
              {t('privacy:Privacy_Contact')}:{' '}
              <a
                className="underline underline-offset-4"
                href={`mailto:${notice.data.contactEmail}`}
              >
                {notice.data.contactEmail}
              </a>
            </p>
          ) : null}
        </div>
      </main>

      <Footer />
    </div>
  )
}
