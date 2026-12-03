import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useNavigate } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'

import { api } from '@/api/client'
import { resetIdentity } from '@/api/session'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { AuthShell } from '@/features/auth/AuthShell'
import { readReturnTo, safeReturnTo, storeReturnTo } from '@/lib/storage'

type VerifyState = 'idle' | 'submitting' | 'invalid'

function readTokenFromUrl(): string | null {
  return new URLSearchParams(window.location.search).get('token')
}

function readReturnToFromUrl(): string | null {
  return safeReturnTo(new URLSearchParams(window.location.search).get('returnTo'))
}

export function VerifyPage() {
  const { t } = useTranslation('auth')
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  // El token se lee una sola vez, antes de que el efecto toque la URL. En
  // StrictMode el efecto se ejecuta dos veces y la segunda ya no lo vería.
  const [token] = useState<string | null>(() => readTokenFromUrl())
  const [returnTo] = useState<string | null>(
    () => readReturnToFromUrl() ?? readReturnTo(),
  )
  const [state, setState] = useState<VerifyState>(token ? 'idle' : 'invalid')

  useEffect(() => {
    if (!token) {
      return
    }

    // El token se queda solo en memoria y desaparece de la barra de direcciones.
    const url = new URL(window.location.href)
    url.searchParams.delete('token')
    window.history.replaceState(null, '', `${url.pathname}${url.search}${url.hash}`)
  }, [token])

  async function handleSubmit() {
    if (!token) {
      setState('invalid')
      return
    }

    setState('submitting')

    try {
      const { data, response } = await api.POST('/api/v1/auth/verify', {
        body: { token },
      })

      if (response.ok && data) {
        storeReturnTo(null)
        await resetIdentity(queryClient, data)
        navigate(returnTo ?? '/', { replace: true })
        return
      }

      setState('invalid')
    } catch {
      setState('invalid')
    }
  }

  if (state === 'invalid') {
    return (
      <AuthShell title={t('Verify_Invalid_Title')}>
        <div className="flex flex-col gap-4">
          <Alert variant="destructive">
            <AlertDescription>{t('Verify_Invalid_Body')}</AlertDescription>
          </Alert>
          <Button asChild variant="outline">
            <Link to="/login">{t('Verify_NewLink')}</Link>
          </Button>
        </div>
      </AuthShell>
    )
  }

  return (
    <AuthShell title={t('Verify_Title')}>
      <div className="flex flex-col gap-4">
        <p className="text-sm text-muted-foreground">{t('Verify_Intro')}</p>
        <Button onClick={handleSubmit} disabled={state === 'submitting'}>
          {t('Verify_Submit')}
        </Button>
      </div>
    </AuthShell>
  )
}
