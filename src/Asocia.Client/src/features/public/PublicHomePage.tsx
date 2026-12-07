import { useTranslation } from 'react-i18next'

import { useMe } from '@/api/me'
import { LanguageSwitcher } from '@/app/layout/LanguageSwitcher'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'

import { usePublicHome, useRevealPublicContact } from './api'

// Enlace público al código fuente: no es un dato de ninguna asociación.
const REPOSITORY_URL = 'https://github.com/mguadarrama/asocia'

/**
 * Portada pública de "/". Se sirve sin sesión y fuera del layout de la
 * intranet. El texto es plano (se respetan los saltos de línea) y llega del
 * servidor en el idioma elegido; nunca se interpreta como HTML.
 */
export function PublicHomePage() {
  const { t } = useTranslation(['public', 'common'])
  const home = usePublicHome()
  const me = useMe()
  const revealContact = useRevealPublicContact()

  const data = home.data
  const contact = revealContact.data
  const email = contact?.email ?? null
  const phone = contact?.phone ?? null
  // El email y el teléfono no llegan hasta que se pulsan: la portada solo
  // dice si existen (hasContactEmail, hasPhone). La dirección sí viene.
  const hasContact = Boolean(data?.hasContactEmail || data?.hasPhone || data?.address)
  const canRevealContact = Boolean((data?.hasContactEmail || data?.hasPhone) && !contact)
  const revealFailed = revealContact.isError
  const rateLimited = revealContact.error?.message === 'public_contact_429'
  const accessHref = me.data ? '/app' : '/app/login'

  return (
    <div className="flex min-h-svh flex-col bg-background text-foreground">
      <header className="border-b border-border">
        <div className="mx-auto flex w-full max-w-5xl flex-wrap items-center gap-3 px-4 py-3 md:px-6">
          {data?.hasLogo ? (
            <img
              src="/api/v1/settings/logo"
              alt=""
              className="h-10 w-auto max-w-40 rounded-sm object-contain"
            />
          ) : null}
          <h1 className="min-w-0 flex-1 truncate text-lg font-semibold">
            {data?.associationName ?? t('common:App_Name')}
          </h1>
          <LanguageSwitcher />
          <Button asChild>
            <a href={accessHref}>{t('Public_Access')}</a>
          </Button>
        </div>
      </header>

      <main className="mx-auto flex w-full max-w-3xl flex-1 flex-col gap-8 px-4 py-10 md:px-6 md:py-16">
        {home.isPending ? (
          <div className="flex flex-col gap-3" aria-hidden="true">
            <Skeleton className="h-4 w-full" />
            <Skeleton className="h-4 w-5/6" />
            <Skeleton className="h-4 w-3/6" />
          </div>
        ) : null}

        {home.isError ? (
          <Alert variant="destructive">
            <AlertDescription className="flex flex-col items-start gap-3">
              <span>{t('common:errors.network')}</span>
              <Button variant="outline" size="sm" onClick={() => void home.refetch()}>
                {t('common:Common_Retry')}
              </Button>
            </AlertDescription>
          </Alert>
        ) : null}

        {data?.presentation ? (
          <p className="whitespace-pre-line text-base leading-relaxed">{data.presentation}</p>
        ) : null}

        {hasContact ? (
          <section aria-labelledby="public-contact-title" className="flex flex-col gap-2">
            <h2 id="public-contact-title" className="text-lg font-semibold">
              {t('Public_Contact_Title')}
            </h2>
            <ul className="flex flex-col gap-1 text-sm">
              {email ? (
                <li>
                  <a className="underline underline-offset-4" href={`mailto:${email}`}>
                    {email}
                  </a>
                </li>
              ) : null}
              {phone ? (
                <li>
                  <a className="underline underline-offset-4" href={`tel:${phone}`}>
                    {phone}
                  </a>
                </li>
              ) : null}
              {data?.address ? (
                <li className="whitespace-pre-line">{data.address}</li>
              ) : null}
            </ul>
            {canRevealContact ? (
              <div className="flex flex-col items-start gap-2">
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => revealContact.mutate()}
                  disabled={revealContact.isPending}
                >
                  {t('Public_Contact_Show')}
                </Button>
                {revealFailed ? (
                  <p role="alert" className="text-sm text-destructive">
                    {rateLimited
                      ? t('Public_Contact_RateLimited')
                      : t('common:errors.generic')}
                  </p>
                ) : null}
              </div>
            ) : null}
          </section>
        ) : null}

        <a
          href="/app/privacy"
          className="w-fit text-sm underline-offset-4 outline-none hover:underline focus-visible:ring-[3px] focus-visible:ring-ring/50"
        >
          {t('common:Footer_Privacy')}
        </a>
      </main>

      <footer className="border-t border-border">
        <div className="mx-auto flex w-full max-w-5xl flex-col gap-1 px-4 py-4 text-xs text-muted-foreground sm:flex-row sm:items-center sm:justify-between md:px-6">
          <span>{t('Public_Footer')}</span>
          <a
            href={REPOSITORY_URL}
            target="_blank"
            rel="noreferrer"
            className="w-fit rounded-md underline-offset-4 outline-none hover:underline focus-visible:ring-[3px] focus-visible:ring-ring/50"
          >
            {t('Public_Repository')}
          </a>
        </div>
      </footer>
    </div>
  )
}
