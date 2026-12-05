// Un único fichero de test para las cuatro pantallas de Ajustes: los casos
// viven uno por pantalla en los `*.cases.tsx` de al lado (legibles y juntos
// por módulo) y aquí se registran en una sola suite. Así el módulo no abre
// cuatro procesos de Vitest y no ralentiza al resto de la suite.
import './AssociationSettingsPage.cases'
import './PublicHomeSettingsPage.cases'
import './RolesPage.cases'
import './PrivacySettingsPage.cases'
import './EmailOutboxPage.cases'
import './AuditPage.cases'
