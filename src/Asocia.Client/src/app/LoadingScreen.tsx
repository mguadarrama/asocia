import { useTranslation } from 'react-i18next'

import { Skeleton } from '@/components/ui/skeleton'

export function LoadingScreen() {
  const { t } = useTranslation()

  return (
    <div className="flex min-h-svh flex-col items-center justify-center gap-4 p-6">
      <Skeleton className="h-8 w-48" />
      <Skeleton className="h-4 w-64" />
      <span className="sr-only">{t('Page_Loading')}</span>
    </div>
  )
}
