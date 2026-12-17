import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'

import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { useCan } from '@/app/permissions'
import { useEmitPendingReceipts } from '@/features/fees/admin/api'
import { ActionError, PageHeader } from '@/features/fees/admin/components'
import { errorCode } from '@/features/fees/useMyFees'

/** Portada del módulo: las dos pantallas de cuotas, como la página Razor. */
export function FeesHomePage() {
  const { t } = useTranslation(['fees', 'common'])
  const can = useCan()
  const emitPending = useEmitPendingReceipts()
  const [emitted, setEmitted] = useState<number | null>(null)

  async function emitReceipts() {
    try {
      const result = await emitPending.mutateAsync()
      setEmitted(result.emitted)
    } catch {
      // El error se pinta con ActionError desde el estado de la mutación.
    }
  }

  return (
    <div className="flex flex-col gap-6">
      <PageHeader title={t('Fees_Title')} description={t('Fees_Subtitle')} />

      <div className="grid gap-3 sm:grid-cols-2">
        <Card>
          <CardHeader>
            <CardTitle>
              <Link to="/fees/types" className="underline-offset-4 hover:underline">
                {t('Fees_Types_Link')}
              </Link>
            </CardTitle>
          </CardHeader>
          <CardContent className="flex flex-col items-start gap-3">
            <p className="text-sm text-muted-foreground">{t('Fees_Types_Description')}</p>
            <Button asChild variant="outline" size="sm">
              <Link to="/fees/types">{t('Action_Details')}</Link>
            </Button>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>
              <Link to="/fees/charges" className="underline-offset-4 hover:underline">
                {t('Fees_Debts_Link')}
              </Link>
            </CardTitle>
          </CardHeader>
          <CardContent className="flex flex-col items-start gap-3">
            <p className="text-sm text-muted-foreground">{t('Fees_Debts_Description')}</p>
            <Button asChild variant="outline" size="sm">
              <Link to="/fees/charges">{t('Action_Details')}</Link>
            </Button>
          </CardContent>
        </Card>
      </div>

      {can('treasury') ? (
        <Card>
          <CardHeader>
            <CardTitle>{t('Receipt_Title')}</CardTitle>
          </CardHeader>
          <CardContent className="flex flex-col items-start gap-3">
            <p className="text-sm text-muted-foreground">
              {t('Receipt_EmitPending')}
            </p>
            <Button
              variant="outline"
              size="sm"
              disabled={emitPending.isPending}
              onClick={() => void emitReceipts()}
            >
              {t('Receipt_EmitPending')}
            </Button>
            {emitPending.isError ? (
              <ActionError code={errorCode(emitPending.error)} />
            ) : emitted !== null ? (
              <p className="text-sm text-muted-foreground" role="status">
                {t('Receipt_EmitPending_Done', { p0: emitted })}
              </p>
            ) : null}
          </CardContent>
        </Card>
      ) : null}
    </div>
  )
}
