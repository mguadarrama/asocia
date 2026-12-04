import { useEffect, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, Navigate, useSearchParams } from 'react-router'

import { api } from '@/api/client'
import { useMe } from '@/api/me'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { AuthShell } from '@/features/auth/AuthShell'
import { safeReturnTo, storeReturnTo } from '@/lib/storage'

type LoginStatus = 'idle' | 'sent' | 'rate_limited' | 'error'

export function LoginPage() {
  const { t } = useTranslation('auth')
  const { t: tCommon } = useTranslation()
  const [searchParams, setSearchParams] = useSearchParams()
  const me = useMe()
  const [email, setEmail] = useState(() => searchParams.get('email') ?? '')
  const [status, setStatus] = useState<LoginStatus>('idle')
  const [submitting, setSubmitting] = useState(false)

  const returnTo = safeReturnTo(searchParams.get('returnTo'))

  useEffect(() => {
    // Sin returnTo se limpia el que hubiera quedado de un intento anterior.
    storeReturnTo(returnTo)
  }, [returnTo])

  useEffect(() => {
    // El email del enlace de la invitación rellena el campo y desaparece de
    // la URL (`replace`, sin una entrada nueva en el historial).
    if (!searchParams.has('email')) {
      return
    }

    const next = new URLSearchParams(searchParams)
    next.delete('email')
    setSearchParams(next, { replace: true })
  }, [searchParams, setSearchParams])

  if (me.data) {
    return <Navigate to={returnTo ?? '/'} replace />
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSubmitting(true)

    try {
      const { response } = await api.POST('/api/v1/auth/login-link', {
        body: { email },
      })

      setStatus(response.status === 429 ? 'rate_limited' : 'sent')
    } catch {
      setStatus('error')
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <AuthShell title={t('Login_Title')}>
      <div className="flex flex-col gap-4">
        <p className="text-sm text-muted-foreground">{t('Login_Intro')}</p>

        {status === 'sent' ? (
          <Alert>
            <AlertDescription>{t('Login_Sent')}</AlertDescription>
          </Alert>
        ) : null}

        {status === 'rate_limited' ? (
          <Alert variant="destructive">
            <AlertDescription>{t('Login_RateLimited')}</AlertDescription>
          </Alert>
        ) : null}

        {status === 'error' ? (
          <Alert variant="destructive">
            <AlertDescription>{tCommon('errors.network')}</AlertDescription>
          </Alert>
        ) : null}

        <form onSubmit={handleSubmit} className="flex flex-col gap-4">
          <div className="flex flex-col gap-2">
            <Label htmlFor="login-email">{t('Login_Email')}</Label>
            <Input
              id="login-email"
              type="email"
              autoComplete="email"
              required
              value={email}
              onChange={(event) => setEmail(event.target.value)}
              disabled={submitting}
            />
          </div>
          <Button type="submit" disabled={submitting}>
            {t('Login_Submit')}
          </Button>
        </form>

        <Link
          to="/privacy"
          className="text-center text-sm text-muted-foreground underline-offset-4 outline-none hover:underline focus-visible:ring-[3px] focus-visible:ring-ring/50"
        >
          {tCommon('Footer_Privacy')}
        </Link>
      </div>
    </AuthShell>
  )
}
