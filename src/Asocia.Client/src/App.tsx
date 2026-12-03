import { useEffect } from 'react'
import { Outlet, Route, Routes, useNavigate } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'

import { setUnauthorizedHandler } from '@/api/client'
import { resetIdentity } from '@/api/session'
import { AppLayout } from '@/app/layout/AppLayout'
import { RequireAuth } from '@/app/guards/RequireAuth'
import { RequireRole } from '@/app/guards/RequireRole'
import { LoginPage } from '@/features/auth/LoginPage'
import { VerifyPage } from '@/features/auth/VerifyPage'
import { HomePage } from '@/features/home/HomePage'
import { MyFeesPage } from '@/features/fees/MyFeesPage'
import { ChargeCreatePage } from '@/features/fees/admin/ChargeCreatePage'
import { ChargeDetailsPage } from '@/features/fees/admin/ChargeDetailsPage'
import { ChargeGeneratePage } from '@/features/fees/admin/ChargeGeneratePage'
import { FeeChargesPage } from '@/features/fees/admin/FeeChargesPage'
import { FeesHomePage } from '@/features/fees/admin/FeesHomePage'
import { FeeTypeFormPage } from '@/features/fees/admin/FeeTypeFormPage'
import { FeeTypesPage } from '@/features/fees/admin/FeeTypesPage'
import { MemberChargesPage } from '@/features/fees/admin/MemberChargesPage'
import { RecordPaymentPage } from '@/features/fees/admin/RecordPaymentPage'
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
import { CashAccountsPage } from '@/features/ledger/CashAccountsPage'
import { CashPage } from '@/features/ledger/CashPage'
import { CategoriesPage } from '@/features/ledger/CategoriesPage'
import { ClassifyPage } from '@/features/ledger/ClassifyPage'
import { LedgerHomePage } from '@/features/ledger/LedgerHomePage'
import { LedgerMovementsPage } from '@/features/ledger/LedgerMovementsPage'
import { RulesPage } from '@/features/ledger/RulesPage'
import { StatementPage } from '@/features/ledger/StatementPage'
import { AssociationSettingsPage } from '@/features/settings/AssociationSettingsPage'
import { EmailOutboxPage } from '@/features/settings/EmailOutboxPage'
import { PrivacySettingsPage } from '@/features/settings/PrivacySettingsPage'
import { RolesPage } from '@/features/settings/RolesPage'
import { PrivacyNoticePage } from '@/features/privacy/PrivacyNoticePage'

export function App() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  useEffect(() => {
    setUnauthorizedHandler((returnTo) => {
      // Un 401 significa que la sesión ya no vale: no puede quedar nada de
      // la identidad anterior en la caché.
      void resetIdentity(queryClient, null).then(() => {
        navigate(`/login?returnTo=${encodeURIComponent(returnTo)}`, { replace: true })
      })
    })

    return () => setUnauthorizedHandler(null)
  }, [navigate, queryClient])

  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/auth/verify" element={<VerifyPage />} />
      <Route path="/privacy" element={<PrivacyNoticePage />} />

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
        <Route
          path="fees"
          element={
            <RequireRole roles={[...TREASURY_ROLES]}>
              <Outlet />
            </RequireRole>
          }
        >
          <Route index element={<FeesHomePage />} />
          <Route path="types" element={<FeeTypesPage />} />
          <Route path="types/new" element={<FeeTypeFormPage />} />
          <Route path="types/:id/edit" element={<FeeTypeFormPage />} />
          <Route path="charges" element={<FeeChargesPage />} />
          <Route path="charges/new" element={<ChargeCreatePage />} />
          <Route path="charges/generate" element={<ChargeGeneratePage />} />
          <Route path="charges/:id" element={<ChargeDetailsPage />} />
          <Route path="charges/:id/payment" element={<RecordPaymentPage />} />
          <Route path="members/:memberId" element={<MemberChargesPage />} />
        </Route>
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
          path="ledger"
          element={
            <RequireRole roles={BOARD_ROLES}>
              <Outlet />
            </RequireRole>
          }
        >
          <Route index element={<LedgerHomePage />} />
          <Route
            path="cash"
            element={
              <RequireRole roles={TREASURY_ROLES}>
                <CashPage />
              </RequireRole>
            }
          />
          <Route
            path="accounts"
            element={
              <RequireRole roles={TREASURY_ROLES}>
                <CashAccountsPage />
              </RequireRole>
            }
          />
          <Route
            path="categories"
            element={
              <RequireRole roles={TREASURY_ROLES}>
                <CategoriesPage />
              </RequireRole>
            }
          />
          <Route
            path="classify"
            element={
              <RequireRole roles={TREASURY_ROLES}>
                <ClassifyPage />
              </RequireRole>
            }
          />
          <Route
            path="movements"
            element={
              <RequireRole roles={TREASURY_ROLES}>
                <LedgerMovementsPage />
              </RequireRole>
            }
          />
          <Route
            path="rules"
            element={
              <RequireRole roles={TREASURY_ROLES}>
                <RulesPage />
              </RequireRole>
            }
          />
          <Route
            path="statement"
            element={
              <RequireRole roles={BOARD_ROLES}>
                <StatementPage />
              </RequireRole>
            }
          />
        </Route>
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
        <Route
          path="settings"
          element={
            <RequireRole roles={['Admin']}>
              <Outlet />
            </RequireRole>
          }
        >
          <Route index element={<AssociationSettingsPage />} />
          <Route path="roles" element={<RolesPage />} />
          <Route path="privacy" element={<PrivacySettingsPage />} />
          <Route path="email" element={<EmailOutboxPage />} />
        </Route>
      </Route>

      {import.meta.env.DEV ? <Route path="/_ui" element={<UiShowcasePage />} /> : null}

      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  )
}
