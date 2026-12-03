import { useTranslation } from 'react-i18next'

import { useMe } from '@/api/me'
import { LedgerNav, LedgerSkeleton } from '@/features/ledger/LedgerUi'

/** Portada del módulo: la subnavegación lleva a lo que puede ver la sesión. */
export function LedgerHomePage() {
  const { t } = useTranslation('ledger')
  const me = useMe()

  if (!me.data) {
    return <LedgerSkeleton rows={3} />
  }

  return (
    <div className="flex flex-col gap-6">
      <h1 className="text-2xl font-semibold tracking-tight">{t('Nav_Ledger')}</h1>
      <LedgerNav />
    </div>
  )
}
