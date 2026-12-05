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
import { MyDataPage } from '@/features/me/MyDataPage'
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
import { MemberDetailsPage } from '@/features/members/MemberDetailsPage'
import { MemberFormPage } from '@/features/members/MemberFormPage'
import { MemberImportPage } from '@/features/members/MemberImportPage'
import { MembersListPage } from '@/features/members/MembersListPage'
import { CashAccountsPage } from '@/features/ledger/CashAccountsPage'
import { CashPage } from '@/features/ledger/CashPage'
import { CategoriesPage } from '@/features/ledger/CategoriesPage'
import { ClassifyPage } from '@/features/ledger/ClassifyPage'
import { DocumentsPage } from '@/features/ledger/DocumentsPage'
import { ExportPage } from '@/features/ledger/ExportPage'
import { LedgerHomePage } from '@/features/ledger/LedgerHomePage'
import { LedgerMovementsPage } from '@/features/ledger/LedgerMovementsPage'
import { RulesPage } from '@/features/ledger/RulesPage'
import { StatementPage } from '@/features/ledger/StatementPage'
import { AssociationSettingsPage } from '@/features/settings/AssociationSettingsPage'
import { AuditPage } from '@/features/settings/AuditPage'
import { PublicHomeSettingsPage } from '@/features/settings/PublicHomeSettingsPage'
import { EmailOutboxPage } from '@/features/settings/EmailOutboxPage'
import { PrivacySettingsPage } from '@/features/settings/PrivacySettingsPage'
import { RolesPage } from '@/features/settings/RolesPage'
import { PrivacyNoticePage } from '@/features/privacy/PrivacyNoticePage'
import { PublicHomePage } from '@/features/public/PublicHomePage'

export function App({ publicHome = false }: { publicHome?: boolean }) {
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  useEffect(() => {
    // En la portada pública no hay sesión que renovar: un 401 de /me solo
    // significa «no ha entrado», no que haya que mandarlo al login.
    if (publicHome) {
      setUnauthorizedHandler(null)
      return
    }

    setUnauthorizedHandler((returnTo) => {
      // Un 401 significa que la sesión ya no vale: no puede quedar nada de
      // la identidad anterior en la caché.
      void resetIdentity(queryClient, null).then(() => {
        navigate(`/login?returnTo=${encodeURIComponent(returnTo)}`, { replace: true })
      })
    })

    return () => setUnauthorizedHandler(null)
  }, [navigate, publicHome, queryClient])

  if (publicHome) {
    return (
      <Routes>
        <Route path="/" element={<PublicHomePage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Routes>
    )
  }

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
        <Route path="my-data" element={<MyDataPage />} />
        <Route
          path="fees"
          element={
            <RequireRole permission="treasuryRead">
              <Outlet />
            </RequireRole>
          }
        >
          <Route index element={<FeesHomePage />} />
          <Route path="types" element={<FeeTypesPage />} />
          <Route
            path="types/new"
            element={
              <RequireRole permission="treasury">
                <FeeTypeFormPage />
              </RequireRole>
            }
          />
          <Route
            path="types/:id/edit"
            element={
              <RequireRole permission="treasury">
                <FeeTypeFormPage />
              </RequireRole>
            }
          />
          <Route path="charges" element={<FeeChargesPage />} />
          <Route
            path="charges/new"
            element={
              <RequireRole permission="treasury">
                <ChargeCreatePage />
              </RequireRole>
            }
          />
          <Route
            path="charges/generate"
            element={
              <RequireRole permission="treasury">
                <ChargeGeneratePage />
              </RequireRole>
            }
          />
          <Route path="charges/:id" element={<ChargeDetailsPage />} />
          <Route
            path="charges/:id/payment"
            element={
              <RequireRole permission="treasury">
                <RecordPaymentPage />
              </RequireRole>
            }
          />
          <Route path="members/:memberId" element={<MemberChargesPage />} />
        </Route>
        <Route path="forbidden" element={<ForbiddenPage />} />
        <Route
          path="banking"
          element={
            <RequireRole permission="treasuryRead">
              <MovementsPage />
            </RequireRole>
          }
        />
        <Route
          path="banking/import"
          element={
            <RequireRole permission="treasury">
              <ImportPage />
            </RequireRole>
          }
        />
        <Route
          path="banking/imports"
          element={
            <RequireRole permission="treasuryRead">
              <ImportsPage />
            </RequireRole>
          }
        />
        <Route
          path="banking/accounts"
          element={
            <RequireRole permission="treasuryRead">
              <AccountsPage />
            </RequireRole>
          }
        />
        <Route
          path="banking/accounts/:id"
          element={
            <RequireRole permission="treasuryRead">
              <AccountPage />
            </RequireRole>
          }
        />
        <Route
          path="banking/reconcile"
          element={
            <RequireRole permission="treasuryRead">
              <ReconcilePage />
            </RequireRole>
          }
        />
        <Route
          path="ledger"
          element={
            <RequireRole permission="treasuryRead">
              <Outlet />
            </RequireRole>
          }
        >
          <Route index element={<LedgerHomePage />} />
          <Route path="cash" element={<CashPage />} />
          <Route path="documents" element={<DocumentsPage />} />
          <Route path="accounts" element={<CashAccountsPage />} />
          <Route path="categories" element={<CategoriesPage />} />
          <Route path="classify" element={<ClassifyPage />} />
          <Route path="movements" element={<LedgerMovementsPage />} />
          <Route path="rules" element={<RulesPage />} />
          <Route path="statement" element={<StatementPage />} />
          <Route path="export" element={<ExportPage />} />
        </Route>
        <Route
          path="members"
          element={
            <RequireRole permission="board">
              <MembersListPage />
            </RequireRole>
          }
        />
        <Route
          path="members/new"
          element={
            <RequireRole permission="secretary">
              <MemberFormPage mode="create" />
            </RequireRole>
          }
        />
        <Route
          path="members/import"
          element={
            <RequireRole permission="admin">
              <MemberImportPage />
            </RequireRole>
          }
        />
        <Route
          path="members/:id"
          element={
            <RequireRole permission="board">
              <MemberDetailsPage />
            </RequireRole>
          }
        />
        <Route
          path="members/:id/edit"
          element={
            <RequireRole permission="secretary">
              <MemberFormPage mode="edit" />
            </RequireRole>
          }
        />
        <Route
          path="settings"
          element={
            <RequireRole permission="settingsRead">
              <Outlet />
            </RequireRole>
          }
        >
          <Route index element={<AssociationSettingsPage />} />
          <Route path="home" element={<PublicHomeSettingsPage />} />
          <Route path="roles" element={<RolesPage />} />
          <Route path="privacy" element={<PrivacySettingsPage />} />
          <Route path="audit" element={<AuditPage />} />
          <Route
            path="email"
            element={
              <RequireRole permission="admin">
                <EmailOutboxPage />
              </RequireRole>
            }
          />
        </Route>
      </Route>

      {import.meta.env.DEV ? <Route path="/_ui" element={<UiShowcasePage />} /> : null}

      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  )
}
