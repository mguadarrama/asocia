import { Suspense } from 'react'
import { useTranslation } from 'react-i18next'
import { Outlet } from 'react-router'

import { LoadingScreen } from '@/app/LoadingScreen'
import { Breadcrumbs } from '@/app/layout/Breadcrumbs'
import { Footer } from '@/app/layout/Footer'
import { MobileNavigation } from '@/app/layout/MobileNavigation'
import { Sidebar } from '@/app/layout/Sidebar'

export function AppLayout() {
  const { t } = useTranslation()

  return (
    <div className="flex min-h-svh bg-background">
      <a
        href="#main"
        className="sr-only rounded-md bg-primary px-3 py-2 text-primary-foreground focus:not-sr-only focus:absolute focus:top-2 focus:left-2 focus:z-50"
      >
        {t('Skip_ToContent')}
      </a>
      <Sidebar />
      <div className="flex min-w-0 flex-1 flex-col pb-16 md:pb-0">
        <MobileNavigation />
        <main
          id="main"
          className="mx-auto w-full max-w-5xl flex-1 px-4 py-6 md:px-6 md:py-10"
        >
          <Breadcrumbs />
          <Suspense fallback={<LoadingScreen />}>
            <Outlet />
          </Suspense>
        </main>
        <Footer />
      </div>
    </div>
  )
}
