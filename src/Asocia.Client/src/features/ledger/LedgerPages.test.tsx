// Un único fichero de test para las pantallas de Contabilidad: los casos
// viven uno por pantalla en los `*.cases.tsx` de al lado y aquí se registran
// en una sola suite. Así el módulo no abre ocho procesos de Vitest y no
// ralentiza al resto de la suite (los formularios de Socios y Cuotas tienen
// un límite de 5 s por test y son los primeros que se resienten).
import './CashPage.cases'
import './CashAccountsPage.cases'
import './CategoriesPage.cases'
import './ClassifyPage.cases'
import './LedgerMovementsPage.cases'
import './RulesPage.cases'
import './StatementPage.cases'
import './LedgerHomePage.cases'
import './ExportPage.cases'
import './DocumentsPage.cases'
