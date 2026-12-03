import { useEffect } from 'react'
import { Route, Routes, useNavigate } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'

import { meQueryKey } from '@/api/me'
import { setUnauthorizedHandler } from '@/api/client'
import { AppLayout } from '@/app/layout/AppLayout'
import { RequireAuth } from '@/app/guards/RequireAuth'
import { RequireRole } from '@/app/guards/RequireRole'
import { LoginPage } from '@/features/auth/LoginPage'
import { VerifyPage } from '@/features/auth/VerifyPage'
import { HomePage } from '@/features/home/HomePage'
import { MyFeesPage } from '@/features/fees/MyFeesPage'
import { ForbiddenPage } from '@/features/errors/ForbiddenPage'
import { NotFoundPage } from '@/features/errors/NotFoundPage'
import { UiShowcasePage } from '@/features/dev/UiShowcasePage'
import { AccountPage } from '@/features/banking/AccountPage'
import { AccountsPage } from '@/features/banking/AccountsPage'
import { ImportPage } from '@/features/banking/ImportPage'
import { ImportsPage } from '@/features/banking/ImportsPage'
import { MovementsPage } from '@/features/banking/MovementsPage'
import { ReconcilePage } from '@/features/banking/ReconcilePage'
import { TREASURY_ROLES } from '@/features/banking/types'
import { MemberDetailsPage } from '@/features/members/MemberDetailsPage'
import { MemberFormPage } from '@/features/members/MemberFormPage'
import { MemberImportPage } from '@/features/members/MemberImportPage'
import { MembersListPage } from '@/features/members/MembersListPage'
import { BOARD_ROLES, SECRETARY_ROLES } from '@/features/members/roles'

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
        <Route
          path="banking"
          element={
            <RequireRole roles={TREASURY_ROLES}>
              <MovementsPage />
            </RequireRole>
          }
        />
        <Route
          path="banking/import"
          element={
            <RequireRole roles={TREASURY_ROLES}>
              <ImportPage />
            </RequireRole>
          }
        />
        <Route
          path="banking/imports"
          element={
            <RequireRole roles={TREASURY_ROLES}>
              <ImportsPage />
            </RequireRole>
          }
        />
        <Route
          path="banking/accounts"
          element={
            <RequireRole roles={TREASURY_ROLES}>
              <AccountsPage />
            </RequireRole>
          }
        />
        <Route
          path="banking/accounts/:id"
          element={
            <RequireRole roles={TREASURY_ROLES}>
              <AccountPage />
            </RequireRole>
          }
        />
        <Route
          path="banking/reconcile"
          element={
            <RequireRole roles={TREASURY_ROLES}>
              <ReconcilePage />
            </RequireRole>
          }
        />
        <Route
          path="members"
          element={
            <RequireRole roles={BOARD_ROLES}>
              <MembersListPage />
            </RequireRole>
          }
        />
        <Route
          path="members/new"
          element={
            <RequireRole roles={SECRETARY_ROLES}>
              <MemberFormPage mode="create" />
            </RequireRole>
          }
        />
        <Route
          path="members/import"
          element={
            <RequireRole roles={SECRETARY_ROLES}>
              <MemberImportPage />
            </RequireRole>
          }
        />
        <Route
          path="members/:id"
          element={
            <RequireRole roles={BOARD_ROLES}>
              <MemberDetailsPage />
            </RequireRole>
          }
        />
        <Route
          path="members/:id/edit"
          element={
            <RequireRole roles={SECRETARY_ROLES}>
              <MemberFormPage mode="edit" />
            </RequireRole>
          }
        />
      </Route>

      {import.meta.env.DEV ? <Route path="/_ui" element={<UiShowcasePage />} /> : null}

      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  )
}
