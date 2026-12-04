import { useTranslation } from 'react-i18next'
import { useLocation } from 'react-router'

import { navigationBreadcrumbKeys } from '@/app/navigation'

/** Línea pequeña sobre el título: grupo › sección › subpágina. */
export function Breadcrumbs() {
  const { t } = useTranslation()
  const { pathname } = useLocation()
  const keys = navigationBreadcrumbKeys(pathname)

  if (keys.length === 0) {
    return null
  }

  return (
    <nav aria-label={t('Nav_Breadcrumb')} className="mb-2">
      <ol className="flex flex-wrap items-center gap-1 text-sm text-muted-foreground">
        {keys.map((key, index) => {
          const isLast = index === keys.length - 1
          return (
            <li key={key} className="flex items-center gap-1">
              {index > 0 ? <span aria-hidden="true">›</span> : null}
              <span className={isLast ? 'font-medium text-foreground' : undefined}>{t(key)}</span>
            </li>
          )
        })}
      </ol>
    </nav>
  )
}
