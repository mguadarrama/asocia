import { Suspense, useEffect } from 'react'
import { Outlet, Route, Routes, useNavigate } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'

import { setUnauthorizedHandler } from '@/api/client'
import { resetIdentity } from '@/api/session'
import { AppLayout } from '@/app/layout/AppLayout'
import { LoadingScreen } from '@/app/LoadingScreen'
import { lazyPage } from '@/app/lazyPage'
import { RequireAuth } from '@/app/guards/RequireAuth'
import { RequireRole } from '@/app/guards/RequireRole'

// Cada pantalla de features/ va en su propio trozo: la portada pública y el
// login no descargan la intranet. `lazyPage` recarga una vez si el trozo
// caducó por una versión nueva.
const LoginPage = lazyPage(() => import('@/features/auth/LoginPage'), 'LoginPage')
const VerifyPage = lazyPage(() => import('@/features/auth/VerifyPage'), 'VerifyPage')
const HomePage = lazyPage(() => import('@/features/home/HomePage'), 'HomePage')
const MyFeesPage = lazyPage(() => import('@/features/fees/MyFeesPage'), 'MyFeesPage')
const MyDataPage = lazyPage(() => import('@/features/me/MyDataPage'), 'MyDataPage')
const ChargeCreatePage = lazyPage(
  () => import('@/features/fees/admin/ChargeCreatePage'),
  'ChargeCreatePage',
)
const ChargeDetailsPage = lazyPage(
  () => import('@/features/fees/admin/ChargeDetailsPage'),
  'ChargeDetailsPage',
)
const ChargeGeneratePage = lazyPage(
  () => import('@/features/fees/admin/ChargeGeneratePage'),
  'ChargeGeneratePage',
)
const FeeChargesPage = lazyPage(
  () => import('@/features/fees/admin/FeeChargesPage'),
  'FeeChargesPage',
)
const FeesHomePage = lazyPage(() => import('@/features/fees/admin/FeesHomePage'), 'FeesHomePage')
const FeeTypeFormPage = lazyPage(
  () => import('@/features/fees/admin/FeeTypeFormPage'),
  'FeeTypeFormPage',
)
const FeeTypesPage = lazyPage(() => import('@/features/fees/admin/FeeTypesPage'), 'FeeTypesPage')
const MemberChargesPage = lazyPage(
  () => import('@/features/fees/admin/MemberChargesPage'),
  'MemberChargesPage',
)
const RecordPaymentPage = lazyPage(
  () => import('@/features/fees/admin/RecordPaymentPage'),
  'RecordPaymentPage',
)
const ForbiddenPage = lazyPage(() => import('@/features/errors/ForbiddenPage'), 'ForbiddenPage')
const NotFoundPage = lazyPage(() => import('@/features/errors/NotFoundPage'), 'NotFoundPage')
const AccountPage = lazyPage(() => import('@/features/banking/AccountPage'), 'AccountPage')
const AccountsPage = lazyPage(() => import('@/features/banking/AccountsPage'), 'AccountsPage')
const ImportPage = lazyPage(() => import('@/features/banking/ImportPage'), 'ImportPage')
const ImportsPage = lazyPage(() => import('@/features/banking/ImportsPage'), 'ImportsPage')
const MovementsPage = lazyPage(() => import('@/features/banking/MovementsPage'), 'MovementsPage')
const ReconcilePage = lazyPage(() => import('@/features/banking/ReconcilePage'), 'ReconcilePage')
const MemberDetailsPage = lazyPage(
  () => import('@/features/members/MemberDetailsPage'),
  'MemberDetailsPage',
)
const MemberFormPage = lazyPage(() => import('@/features/members/MemberFormPage'), 'MemberFormPage')
const MemberImportPage = lazyPage(
  () => import('@/features/members/MemberImportPage'),
  'MemberImportPage',
)
const MembersListPage = lazyPage(
  () => import('@/features/members/MembersListPage'),
  'MembersListPage',
)
const CashAccountsPage = lazyPage(
  () => import('@/features/ledger/CashAccountsPage'),
  'CashAccountsPage',
)
const CashPage = lazyPage(() => import('@/features/ledger/CashPage'), 'CashPage')
const CategoriesPage = lazyPage(() => import('@/features/ledger/CategoriesPage'), 'CategoriesPage')
const ClassifyPage = lazyPage(() => import('@/features/ledger/ClassifyPage'), 'ClassifyPage')
const DocumentsPage = lazyPage(() => import('@/features/ledger/DocumentsPage'), 'DocumentsPage')
const ExportPage = lazyPage(() => import('@/features/ledger/ExportPage'), 'ExportPage')
const LedgerHomePage = lazyPage(() => import('@/features/ledger/LedgerHomePage'), 'LedgerHomePage')
const LedgerMovementsPage = lazyPage(
  () => import('@/features/ledger/LedgerMovementsPage'),
  'LedgerMovementsPage',
)
const RulesPage = lazyPage(() => import('@/features/ledger/RulesPage'), 'RulesPage')
const StatementPage = lazyPage(() => import('@/features/ledger/StatementPage'), 'StatementPage')
const AssociationSettingsPage = lazyPage(
  () => import('@/features/settings/AssociationSettingsPage'),
  'AssociationSettingsPage',
)
const AuditPage = lazyPage(() => import('@/features/settings/AuditPage'), 'AuditPage')
const PublicHomeSettingsPage = lazyPage(
  () => import('@/features/settings/PublicHomeSettingsPage'),
  'PublicHomeSettingsPage',
)
const EmailOutboxPage = lazyPage(
  () => import('@/features/settings/EmailOutboxPage'),
  'EmailOutboxPage',
)
const PrivacySettingsPage = lazyPage(
  () => import('@/features/settings/PrivacySettingsPage'),
  'PrivacySettingsPage',
)
const RolesPage = lazyPage(() => import('@/features/settings/RolesPage'), 'RolesPage')
const PrivacyNoticePage = lazyPage(
  () => import('@/features/privacy/PrivacyNoticePage'),
  'PrivacyNoticePage',
)
const PublicHomePage = lazyPage(() => import('@/features/public/PublicHomePage'), 'PublicHomePage')

// El escaparate de componentes no se publica: el trozo no se genera en producción.
const UiShowcasePage = import.meta.env.DEV
  ? lazyPage(() => import('@/features/dev/UiShowcasePage'), 'UiShowcasePage')
  : null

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
      <Suspense fallback={<LoadingScreen />}>
        <Routes>
          <Route path="/" element={<PublicHomePage />} />
          <Route path="*" element={<NotFoundPage />} />
        </Routes>
      </Suspense>
    )
  }

  return (
    <Suspense fallback={<LoadingScreen />}>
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

        {UiShowcasePage ? <Route path="/_ui" element={<UiShowcasePage />} /> : null}

        <Route path="*" element={<NotFoundPage />} />
      </Routes>
    </Suspense>
  )
}
