import { useEffect } from 'react'
import { Route, Routes, useNavigate } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'

import { meQueryKey } from '@/api/me'
import { setUnauthorizedHandler } from '@/api/client'
import { AppLayout } from '@/app/layout/AppLayout'
import { RequireAuth } from '@/app/guards/RequireAuth'
import { LoginPage } from '@/features/auth/LoginPage'
import { VerifyPage } from '@/features/auth/VerifyPage'
import { HomePage } from '@/features/home/HomePage'
import { MyFeesPage } from '@/features/fees/MyFeesPage'
import { ForbiddenPage } from '@/features/errors/ForbiddenPage'
import { NotFoundPage } from '@/features/errors/NotFoundPage'
import { UiShowcasePage } from '@/features/dev/UiShowcasePage'

export function App() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  useEffect(() => {
    setUnauthorizedHandler((returnTo) => {
      queryClient.setQueryData(meQueryKey, null)
      navigate(`/login?returnTo=${encodeURIComponent(returnTo)}`, { replace: true })
    })

    return () => setUnauthorizedHandler(null)
  }, [navigate, queryClient])

  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/auth/verify" element={<VerifyPage />} />

      <Route
        path="/"
        element={
          <RequireAuth>
            <AppLayout />
          </RequireAuth>
        }
      >
        <Route index element={<HomePage />} />
        <Route path="my-fees" element={<MyFeesPage />} />
        <Route path="forbidden" element={<ForbiddenPage />} />
      </Route>

      {import.meta.env.DEV ? <Route path="/_ui" element={<UiShowcasePage />} /> : null}

      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  )
}
