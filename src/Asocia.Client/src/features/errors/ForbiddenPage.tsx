import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'

import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'

export function ForbiddenPage() {
  const { t } = useTranslation()

  return (
    <Card className="mx-auto w-full max-w-lg">
      <CardHeader>
        <CardTitle>{t('Page_Forbidden_Title')}</CardTitle>
      </CardHeader>
      <CardContent className="flex flex-col gap-4">
        <p className="text-sm text-muted-foreground">{t('Page_Forbidden_Body')}</p>
        <Button asChild variant="outline" className="self-start">
          <Link to="/">{t('Nav_Home')}</Link>
        </Button>
      </CardContent>
    </Card>
  )
}
