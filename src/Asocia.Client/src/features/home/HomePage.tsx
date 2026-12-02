import { useTranslation } from 'react-i18next'

import { useMe } from '@/api/me'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'

export function HomePage() {
  const { t } = useTranslation()
  const { data: me } = useMe()

  if (!me) {
    return null
  }

  return (
    <div className="flex flex-col gap-6">
      <h1 className="text-2xl font-semibold tracking-tight">
        {t('Home_Greeting', { p0: me.displayName })}
      </h1>
      <Card>
        <CardHeader>
          <CardTitle>{t('Welcome_Title')}</CardTitle>
        </CardHeader>
        <CardContent>
          <p className="text-sm text-muted-foreground">{t('Welcome_Body')}</p>
        </CardContent>
      </Card>
    </div>
  )
}
