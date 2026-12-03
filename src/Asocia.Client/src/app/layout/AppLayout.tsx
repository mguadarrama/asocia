import { useTranslation } from 'react-i18next'
import { Outlet } from 'react-router'

import { Footer } from '@/app/layout/Footer'
import { Header } from '@/app/layout/Header'

export function AppLayout() {
  const { t } = useTranslation()

  return (
    <div className="flex min-h-svh flex-col bg-background">
      <a
        href="#main"
        className="sr-only rounded-md bg-primary px-3 py-2 text-primary-foreground focus:not-sr-only focus:absolute focus:top-2 focus:left-2 focus:z-50"
      >
        {t('Skip_ToContent')}
      </a>
      <Header />
      <main id="main" className="mx-auto w-full max-w-5xl flex-1 px-4 py-6 md:px-6 md:py-10">
        <Outlet />
      </main>
      <Footer />
    </div>
  )
}
