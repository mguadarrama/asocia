# Frontend (React) — notas de zona

La app vive en `src/Asocia.Client`. Consume la API `/api/v1` de `Asocia.Web` y se publica en `/app`. **Móvil primero.**

Lo que hay que saber antes de tocar una pantalla:

- Nada de texto de interfaz escrito a mano: todo por **i18next** (`es` y `ca`).
- Nada de colores escritos a mano: solo clases del tema de `src/index.css`.
- El cliente de la API es **generado**: no se edita `src/api/schema.d.ts` a mano.

## Entrada por defecto (tareas 240 y 242b)

- **React es la única interfaz desde la tarea 242b.** `GET /` redirige (302) a `/app/`, el email del enlace mágico abre `/app/auth/verify?token=…` y, sin sesión, la cookie redirige a `/app/login?returnTo=…`. Las rutas antiguas de Razor (`/Members`, `/Fees`…) dan 404. Los enlaces internos de React no apuntan a rutas del servidor.
- El `VerifyPage` no consume el token solo: lo quita de la URL y espera a que se pulse «Entrar» (así los antivirus que abren el enlace no lo gastan). Los tests de `tests/Asocia.E2E/React/` son los que cubren el recorrido completo de login.
- **Aviso de privacidad público:** `/privacy` es una ruta sin sesión (`PrivacyNoticePage`) que lee `GET /api/v1/privacy-notice?culture=…`; el texto puede ser el que guarde la asociación o el de por defecto en el idioma de la interfaz. Se enlaza desde el login y desde el `Footer` de `AppLayout`. No se renderiza HTML: el aviso llega en párrafos y se pinta como texto.

## Retirada de Razor (tarea 242b)

- Ya no hay `src/Asocia.Web/Pages/`, `Navigation/`, TagHelpers, htmx ni `wwwroot/{css,js,lib,fonts}`. No añadas `AddRazorPages`/`MapRazorPages` ni `.cshtml`: la única interfaz es React en `/app`.
- Los `.resx` que quedan son solo los que usan emails o el servidor (`Auth`, `Members`, `Fees` y `Ledger` para los CSV y `Privacy` para el aviso por defecto). `Banking`, `Email`, `Settings`, `Shared` y `Validation` se borraron con sus páginas; no los resucites para una pantalla nueva: el texto va en los JSON de i18next. En `Ledger` solo están las cabeceras y los valores sintéticos de la exportación para la gestoría, que genera el servidor.
- El menú, los badges y `SetCulture` eran de Razor: el menú es `src/app/navigation.ts` y el idioma lo lleva `src/i18n/`.

## Dónde va cada cosa

```
src/api/            cliente openapi-fetch, schema generado, CSRF, errores, useMe y ajustes públicos
src/app/            App.tsx (rutas), layout/, guards/ y navigation.ts (menú)
src/components/ui/  componentes de shadcn/ui sobre Radix (no cambiar colores a mano)
src/features/<modulo>/  pantallas, hooks y tests del módulo
src/features/privacy/ aviso de privacidad público y su hook
src/i18n/           init, idioma guardado y cambio de idioma
src/lib/            utilidades (cn, localStorage y sessionStorage con try/catch)
src/locales/<es|ca>/<namespace>.json
scripts/            i18n:import y check:colors
```

## Añadir un módulo a la app

1. Crea `src/features/<modulo>/` con sus pantallas (`MembersListPage.tsx`, …). Los hooks de datos del módulo viven ahí o en `src/api/` si son compartidos.
2. Añade la ruta en `src/app/App.tsx`, dentro del bloque que ya tiene `AppLayout`, o envuélvela en las guardas que toque.
3. Añade la entrada de menú en `src/app/navigation.ts`:

```ts
{
  to: '/members',
  labelKey: 'members:Members_Title', // namespace:clave
  requiresAuth: true,
  roles: ['Secretary', 'Admin'],     // opcional: sin roles, la ve cualquier socio
}
```

`visibleNavigationItems` esconde las entradas que el socio no puede ver. La guarda de la ruta es la que manda: un enlace escondido no protege nada. En la tarea 244 el menú pasó a `visibleNavigationGroups` y las entradas declaran una `permission` de `app/permissions.ts`.

## Traducciones

- Un namespace por módulo (`members`, `fees`, `banking`, `ledger`, `settings`, `email`, `privacy`…) y `common` para lo compartido. Los ficheros van en `src/locales/<es|ca>/<namespace>.json` y **se cargan solos** (`import.meta.glob`): no hay que registrarlos.
- En las pantallas, usa el namespace del módulo: `const { t } = useTranslation('members')` y `t('Members_Title')`. Para claves de otro namespace: `t('common:Nav_Home')` o `const { t } = useTranslation(['members', 'common'])`.
- **Los textos del servidor no se copian a mano**: `npm run i18n:import` genera los JSON desde los `.resx` (`Shared` y `Validation` van a `common`). Conserva las claves y convierte `{0}` en `{{p0}}`; en React se pasan como `t('Home_Greeting', { p0: nombre })`.
- Si añades claves a mano en un JSON generado, `i18n:import` las conserva. Aun así, lo normal es que el texto venga del `.resx` del módulo y se ejecute el script.
- **Siempre los dos idiomas**: si añades una clave en `es`, añádela en `ca`.

## Llamar a la API con TanStack Query

El cliente es `api` (`src/api/client.ts`), tipado con `openapi-fetch` y `schema.d.ts`:

```ts
import { useQuery } from '@tanstack/react-query'
import { api } from '@/api/client'

export function useMembers() {
  return useQuery({
    queryKey: ['members', 'list'],
    queryFn: async () => {
      const { data, error, response } = await api.GET('/api/v1/members')
      if (!response.ok || !data) {
        throw new Error(error?.code ?? `members_${response.status}`)
      }
      return data
    },
  })
}
```

- `QueryClient` común en `src/api/queryClient.ts`; en los tests se inyecta uno con `retry: false`.
- Para mutaciones, `useMutation` y, al terminar, invalida o actualiza las claves afectadas con `queryClient`.
- `useMe()` devuelve el socio con sesión (`null` si no hay) y `usePublicSettings()` el nombre de la asociación y el idioma por defecto.
- **CSRF es automático**: el middleware añade `X-XSRF-TOKEN` en POST, PUT, PATCH y DELETE, pide el token a `/api/v1/auth/csrf` y lo repite una vez si el servidor responde `csrf.invalid`. No lo gestiones desde las pantallas.
- Si una ruta protegida devuelve **401**, el cliente avisa a `App.tsx`, que llama a `resetIdentity()` (vacía la caché y deja `me` en `null`) y lleva al login con la ruta de vuelta.

## Tipos de la API

- `src/api/schema.d.ts` se genera desde `openapi/v1.json` con `npm run api:gen`. **No se edita a mano.**
- Los tipos se toman de `components['schemas'][...]` con **el mismo nombre que el DTO de .NET**, no con un alias inventado: `components['schemas']['MeResponse']`, `components['schemas']['PublicSettingsResponse']`. Si el servidor renombra el DTO, se regenera y el compilador avisa.
- En `src/api/*.ts` puedes exportar un alias corto para la pantalla (`export type Me = components['schemas']['MeResponse']`), pero el nombre del contrato siempre es el del DTO.
- Ids e importes son `number` (no `string | number`): si aparece la unión, el contrato se ha generado con `NumberHandling` laxo. No la tapes con `Number(...)`; regénéralo tras arreglar la API.
- Las fechas sin hora son `string` con formato `date` (`"2026-01-15"`), no `Date` de JavaScript.

## Errores de la API

La API devuelve `application/problem+json` con un `code` estable (`auth.link_invalid`, `validation.failed`, `csrf.invalid`…). **No traduzcas el `detail`**: traduce el código.

```ts
import { readProblem, translateApiError } from '@/api/errors'

const problem = await readProblem(response)
const message = translateApiError(t, problem) // busca errors.<code> en common
```

Las traducciones están en `common.json` bajo `errors`:

```json
"errors": {
  "auth": { "link_invalid": "Este enlace ya no vale. Pide uno nuevo." },
  "validation": { "required": "Este campo es obligatorio." },
  "generic": "Algo ha ido mal. Inténtalo de nuevo."
}
```

Si el código no existe, se muestra `errors.generic`. Para los errores de validación por campo, `translateFieldError(t, 'required')` busca `errors.validation.<código>`. Añade los códigos nuevos a los dos idiomas.

## Guardas de ruta

- `RequireAuth`: sin sesión manda a `/login` con `?returnTo=…`. El login guarda esa ruta y el verify vuelve a ella.
- La ruta de vuelta es **solo el pathname**: nunca la query string, que puede llevar filtros con datos personales (por ejemplo una búsqueda de Socios). El mismo criterio vale para el 401 del cliente.
- `RequireRole permission="treasury"`: exige sesión y la política de `app/permissions.ts`; si no, `/forbidden`.
- Se usan en `App.tsx` alrededor del layout o de una ruta concreta. No sustituyen la comprobación del servidor: son solo experiencia de usuario.

Los roles del contrato son `Treasurer`, `Secretary`, `President` y `Admin`. Un socio sin rol de gestión ve su área, no las pantallas de Junta.

## Sesión y caché

- Un cambio de identidad en la misma pestaña lo centraliza `resetIdentity(queryClient, me)` en `src/api/session.ts`: `cancelQueries()` y `clear()`, y después deja `me` con la identidad que acaba de confirmar el servidor (`null` al cerrar sesión o tras un 401). Lo usan el verify, el cierre de sesión y el 401 de `App.tsx`. No limpies la caché a mano en otro sitio.
- Las claves de las consultas privadas del socio llevan el `memberId`: `myFeesQueryKey(memberId)` es `['fees', 'my', <id>]`. Así dos identidades nunca comparten datos aunque el `staleTime` no haya caducado. Si añades otra consulta privada, incluye la identidad en la clave.
- El cierre de sesión solo navega al login si el servidor confirma (o si responde 401, que ya no había sesión). Si falla, la cookie sigue viva: `Header` enseña `auth:Logout_Error` y el botón se puede volver a pulsar.

## Tema y componentes

- `src/index.css` es el **único** sitio con colores: variables `oklch`, tema claro y oscuro, mapeadas en `@theme inline`.
- En las pantallas usa `bg-background`, `bg-card`, `text-foreground`, `text-muted-foreground`, `border-border`, `bg-primary`, `text-destructive`…
- Componentes disponibles: `button`, `input`, `label`, `card`, `table`, `dialog`, `dropdown-menu`, `select`, `tabs`, `badge`, `alert`, `skeleton`, `separator`, `sheet` y `checkbox`, más `cn()` en `src/lib/utils.ts`.
- En móvil, los menús y paneles laterales son `Sheet`; las ventanas modales, `Dialog`.
- `npm run check:colors` tiene que pasar. Si un componente de shadcn necesita un color nuevo, se añade como variable al tema, no como clase de la paleta.

## Idioma

`initI18n()` se ejecuta antes de montar React (`src/main.tsx`). El orden es: idioma guardado en `localStorage` → `defaultCulture` de `/api/v1/settings/public` → `es`. El selector del menú del usuario usa `setLanguage`, que guarda la preferencia y actualiza `<html lang>`. Desde la tarea 251 el idioma ya no está en una cabecera: vive en el menú del usuario (`Sidebar`), pero `languageLabelKey` se comparte desde `app/layout/LanguageSwitcher.tsx`.

Todo acceso a `localStorage`/`sessionStorage` va con `try/catch` (modo privado, permisos). No guardes tokens en el almacenamiento: el de CSRF vive en memoria y el de verificación también. La **ruta de vuelta** va en `sessionStorage` y se borra al leerla; lo persistente permitido son solo preferencias de interfaz: el idioma (`asocia.language`) y el plegado de la columna (`asocia.sidebar.collapsed`).

## Inicio por rol (tareas 230 y 245)

- `/` (Inicio) enseña el saludo y un bloque por cada parte del resumen que devuelve `GET /api/v1/home/summary`, cada uno con sus enlaces. **Desde la 245 no llama a `/me/fees`**: el bloque del socio llega dentro del resumen, con `pendingCount` y `pendingAmount`. `/my-fees` sigue usando `useMyFees` y `myFeesQueryKey(memberId)` (`['fees', 'my', <id>]`).
- `src/features/home/api.ts` tiene `useHomeSummary` y `homeSummaryQueryKey(memberId)` (`['home', 'summary', <id>]`, también con la identidad para no compartir caché). El servidor decide qué bloques llegan (`member`, `treasury`, `secretary`, `accounts`, `admin`); los que no llegan son `null` y la página no los pinta. No calcules permisos de bloques en React: el contrato ya los filtra.
- Los botones de operar viven dentro del bloque que los permite: `treasury` (Treasurer/Admin) trae Importar y Revisar; el bloque de cuentas (Secretary/President/Admin) solo tiene el enlace al Estado de cuentas. Un Presidente o un Secretario nunca reciben el bloque de tesorería, así que no ven «Importar» ni «Revisar».
- Las etiquetas están en `common.json` (`Home_*`, incluidos `Home_Secretary_*`, `Home_Tile_Unclassified`, `Home_Tile_Overdue`, `Home_Tile_PendingCollect` y `Home_Accounts_Title`) y reutilizan las de otros módulos (`banking:Import_Title`, `banking:Reconcile_Title`, `email:Outbox_*`, `members:Nav_Members`).
- `/my-fees` es de cualquier socio (`RequireAuth`), sin rol: `GET /api/v1/me/fees`. La API devuelve las cuotas por vencimiento; la pantalla las reordena dejando primero las pendientes o parciales, la más antigua antes, y después las pagadas y anuladas.
- El dinero y las fechas se formatean en `src/features/fees/format.ts` con `Intl` y `es-ES`/`ca-ES`. Las fechas `YYYY-MM-DD` se construyen como fecha local para no perder un día por la zona horaria. Los importes de `Intl` llevan espacio duro: en los tests, normalízalo antes de buscar el texto.
- La tabla de `/my-fees` se oculta en el móvil (`hidden md:block`) y en su lugar salen tarjetas (`md:hidden`); por eso un mismo dato aparece dos veces en el DOM de los tests: limita las búsquedas con `within(screen.getByRole('table'))`.
- Los errores del módulo se traducen con `translateApiError` desde `common` (`errors.fees.not_found` incluido). El reintento vuelve a lanzar la consulta, no recarga la página.

## Cuotas de la Junta (tarea 232)

- Rutas bajo `/fees`, todas con `treasuryRead` (Treasurer, Secretary, President, Admin) para consultar: `/fees` (portada del módulo), `/fees/charges` (Quién debe qué), `/fees/charges/:id`, `/fees/members/:memberId`, `/fees/types`; con `treasury` (Treasurer, Admin) las de operar: `/fees/charges/new`, `/fees/charges/generate`, `/fees/charges/:id/payment`, `/fees/types/new` y `/fees/types/:id/edit`. El menú tiene una sola entrada, «Cuotas»; los tipos están dentro.
- Todo vive en `src/features/fees/admin/`: `api.ts` (claves `feesKeys` y hooks), `components.tsx` (cabecera, estados vacío/error/carga, `ConfirmDialog`), `format.ts` (importes, fechas, concepto del mes) y una pantalla por fichero con su test.
- Endpoints: `/api/v1/fee-types` (lista con `show=all`, ficha, alta, edición, `toggle-active`, borrado y `assign-to-active-members`) y `/api/v1/fee-charges` (lista con filtros, `create-form`, `generate-form`, `generate`, `by-member/{id}`, ficha, alta, `cancel`, `payment-form`, `payments`, borrado de pago y `undo-reconciliation`). La exportación es un **enlace directo** a `/api/v1/fee-charges/export` con los filtros: el navegador descarga el CSV y no hace falta tocar blobs.
- Los **selects son nativos** con las clases del tema (`NativeSelect`): en el móvil abren el selector del sistema, no necesitan portal y funcionan en jsdom. Los campos de importe aceptan coma o punto (`parseAmount`) y se envían como número; las fechas van como `type="date"` con `yyyy-MM-dd`.
- El concepto de una cuota mensual se guarda neutro (`2026-03`): `formatConcept` lo pinta como «Marzo 2026» / «Març 2026» según el idioma. Los importes y fechas salen de `features/fees/format.ts`.
- Después de cualquier escritura se invalida `['fees']`, que incluye «mis cuotas»: un pago o una anulación cambia lo que ve el socio. Las acciones destructivas o irreversibles (borrar tipo, anular cuota, quitar pago, deshacer conciliación) piden confirmación con el mismo texto de siempre.
- Códigos de error del módulo en `common.json` → `errors.fees.*` y `errors.validation.*` (no se traduce el `detail`). `FeesApiError` conserva los `errors` por campo de `validation.failed` y hereda de `ApiProblemError`, así que `errorCode` funciona igual que en «mis cuotas».

## Cuotas pendientes e invitación (tarea 241)

- Los GET de cuotas y de conciliación **ya no escriben**: `useEnsureDueCharges()` (`src/features/fees/useEnsureDueCharges.ts`) hace un único `POST /api/v1/fee-charges/ensure-due` por montaje (un `ref` lo guarda, así que StrictMode no lo repite) y solo con rol de Tesorería. Si devuelve `created > 0`, invalida `['fees']` y `['banking', 'reconcile']`; si falla, se ignora y la pantalla se pinta igual. Lo usan `/fees/charges` y `/banking/reconcile`.
- El enlace de la invitación por email es `/app/login?email=…`; `LoginPage` rellena el campo con ese parámetro y lo quita de la URL con `replace` para no dejarlo en el historial.

## Mis datos (tarea 246)

- Ruta `/my-data` dentro de `RequireAuth` (cualquier sesión). El menú lo añade la tarea 244: `navigation.ts` no se toca aquí.
- Todo vive en `src/features/me/`: `api.ts` (clave `['me', 'profile', memberId]`, como el resto de consultas privadas) y `MyDataPage.tsx`.
- **La descarga es un enlace directo** a `/api/v1/me/export` con `download`: el servidor responde `Content-Disposition: attachment` y el navegador baja el JSON sin pasar por blobs, igual que el CSV de cuotas. El test comprueba el `href` y el atributo; jsdom no implementa la descarga.
- Namespace propio `mydata` (es y ca). Reutiliza `settings:Roles_Role_*` para los cargos y `members:LeaveReason_*` para el motivo de baja; no los dupliques.
- El email de la nota de corrección viene en `/me/profile` (`associationContactEmail`), no de `/settings/public`: los ajustes públicos no llevan datos de contacto.
- La página esconde las filas sin valor (alias, teléfono, notas…) y, en una cuenta técnica, el número de socio y la fecha de alta (esa fecha sería la de creación).

## Ajustes, privacidad y emails (tarea 235)

- Rutas bajo `/settings`: `/settings` (Asociación), `/settings/roles` y `/settings/privacy` con `settingsRead` (President, Admin); `/settings/email` con `admin`. El menú tiene una sola entrada, «Configuración»; dentro, `SettingsSubNav` enseña las cuatro pantallas al Admin y esconde **Emails** al Presidente. El Presidente ve los formularios en solo lectura y sin Guardar, y no puede asignar roles ni gestionar cuentas técnicas.
- Todo vive en `src/features/settings/`: `api.ts` (claves `settingsKeys` y hooks), `components.tsx` (subnavegación, cabecera, estados vacío/error/carga, campos y `ConfirmDialog`), `format.ts` (fechas), `errors.ts` y una pantalla por fichero.
- Endpoints: `/api/v1/settings` (GET/PUT), `/api/v1/settings/logo` (PUT multipart con el campo `logo`; el GET es anónimo y se pinta con `<img src>`), `/api/v1/roles` (GET con `?query=`) y `/api/v1/roles/{memberId}` (PUT con `{ roles }`), `/api/v1/roles/system-accounts` (alta, `activate`, `deactivate` y DELETE), `/api/v1/privacy` (GET), `/api/v1/privacy/notice` (PUT), `/api/v1/privacy/candidates/{memberId}/anonymize` y `/api/v1/privacy/anonymize-all` (POST con `{ confirmation }`), y `/api/v1/email/outbox` (GET y `retry`).
- El logo se sube **aparte** de los demás ajustes. Tras guardar o subir se invalidan los ajustes y `['settings', 'public']`, porque cambian el nombre y el logo de la cabecera.
- La anonimización y el borrado de una cuenta técnica piden confirmación en un `Dialog`; el número de socio o la cantidad se escriben dentro. `settings.confirmation_mismatch` es el único código que usa `detail`: lleva el valor que había que escribir y `translateSettingsError` lo interpola en el aviso.
- Los códigos `settings.*` y las claves de validación nuevas (`culture`, `time_zone`, `max_size`, `invalid_type`) están en `common.json` (es y ca). Los errores por campo del formulario de ajustes y de la cuenta técnica llegan en `validation.failed` (`name`, `shortName`, `logo`, `firstName`, `email`…).
- Los tests de las cuatro pantallas se registran desde un único `SettingsPages.test.tsx` que importa los `*.cases.tsx` de cada pantalla: un solo proceso de Vitest para el módulo. Desde la tarea 208 el límite por test es de 15 s (`vite.config.ts`), pero agrupar sigue ahorrando procesos y memoria a la suite completa.

## Permisos (tarea 244)

- Las políticas viven **solo** en `src/app/permissions.ts`: `treasury` (Treasurer, Admin), `treasuryRead` (Treasurer, Secretary, President, Admin), `secretary` (Secretary, Admin), `board` (los cuatro), `settingsRead` (President, Admin) y `admin` (Admin). Son las mismas de `docs/roles.md` y de la API.
- `useCan()` devuelve una función: `const can = useCan(); can('treasury')`. `hasPermission(roles, policy)` sirve para código sin hook. `RequireRole` recibe `permission="…"`, no una lista de roles.
- **Modo consulta:** quien tiene `treasuryRead` o `board` ve las pantallas, pero los componentes no pintan las acciones que necesitan `treasury`, `secretary` o `admin`. No basta con esconder el enlace del menú: cada bloque de botones comprueba su política.
- El **menú** sale de `navigation.ts` y se pinta en la columna lateral (tarea 251): Inicio, Mi área (Mis cuotas y Mis datos), Socios, Tesorería (Cuotas, Banco y Caja con sus subpáginas) y Configuración (Ajustes). La entrada «Tipos de cuota» es una subpágina de Cuotas, no una entrada de primer nivel.
- `useEnsureDueCharges()` solo se ejecuta con `treasury`.
- **Cambiar email de una persona con cargo:** diálogo en la ficha (`ChangeEmailDialog`). El endpoint `PUT /api/v1/members/{id}/email` lo crea la 243; mientras el cliente generado no lo tenga, `useChangeMemberEmail` hace la petición a mano con `TODO(243)`. La ficha no sabe si el socio tiene cargo (el DTO actual no lo dice): el botón se enseña a `board` y el servidor responde 403 si no procede.
- Tests: `app/navigation.test.ts` cubre el menú por rol; `features/*/*Permissions.test.tsx` cubre que en modo consulta no salen los botones de operar.

## Navegación lateral (tarea 251)

- **Sin barra de arriba.** En escritorio manda `app/layout/Sidebar.tsx` (columna `sticky`, `md:flex`); en el móvil, `app/layout/MobileNavigation.tsx` pinta la cabecera fina con ☰ y las iniciales, la barra de abajo y un `Sheet` por la izquierda que reutiliza `SidebarContent`. `Header.tsx` es ya solo esa cabecera del móvil.
- **Un solo sitio para el árbol:** `navigation.ts` guarda grupos, entradas, iconos (`LucideIcon`), subpáginas y la `permission` de cada una. `visibleSubItems()` aplica la misma política que la ruta de `App.tsx` (por ejemplo, Importar extracto y Revisar ingresos solo con `treasury`; Emails solo con `admin`).
- **Secciones desplegables:** la sección de la ruta actual se abre sola; su flecha la abre y la cierra a mano (`aria-expanded`). Al pulsar una sección con subpáginas estando plegada, la columna se despliega y la sección se abre. Una sección con subpáginas **no lleva `aria-current`**: el `aria-current="page"` es de la subpágina exacta; la sección se marca con el fondo.
- **Plegado:** `asocia.sidebar.collapsed` (`'true'`/`'false'`) en `localStorage`, leído en el primer render y escrito al pulsar el botón. Plegada solo se ven iconos (con `title` y `aria-label`), las iniciales del usuario y el botón de desplegar.
- **Sin duplicar el menú en el DOM:** la columna de escritorio y el `Sheet` no se montan a la vez con contenido duplicado (el `Sheet` solo existe abierto). Aun así, en jsdom no hay CSS: los tests de la columna usan `data-testid="sidebar-nav"` y los de la barra inferior `data-testid="bottom-nav"`.
- **Barra inferior:** las reglas de permisos están en `mobileNavigation()` y se aplican en orden Admin → `treasury` → `board` → sin cargo. «Más» abre el mismo panel.
- **Migas de pan:** `navigationBreadcrumbKeys(pathname)` devuelve grupo › sección › subpágina; `Breadcrumbs` las pinta sobre el título de cada pantalla dentro de `AppLayout`. `findNavigationLocation()` también da el título de la cabecera del móvil.
- **Textos:** los nuevos van en `common.json` (`Nav_Group_MyArea`, `Nav_Collapse`, `Nav_Expand`, `Nav_More`, `Nav_Sub_*`, `Nav_Role_Member`…) y `members:Nav_Register` para no repetir «Socios» como título y como entrada. El grupo se llama Configuración y la sección Ajustes (`settings:Nav_Settings`).
- **Subnavegación de cada módulo:** `BankingNav`, `LedgerNav`, `SettingsSubNav` y los enlaces de `FeesHomePage` se mantienen. No estorban y siguen siendo la forma rápida de cambiar de subpágina con la columna plegada; el menú lateral y ellos comparten las mismas rutas y políticas.
- **No se añadió** el componente `sidebar` de shadcn: con `radix-ui` ya instalado se hizo con `Button`, `Sheet` y `DropdownMenu`; así no hay dependencias nuevas ni ficheros de `components/ui` de más.

## Capital social (tarea 252)

- Solo aparece cuando la API lo activa: la ficha (`GET /members/{id}`) y la lista (`GET /members`) traen `capitalEnabled`. No se consulta `/settings/public` para esto.
- Todo vive en `features/members/CapitalSection.tsx` y en los hooks `useMemberCapital`, `useCapitalOverview`, `useAddCapitalEntry`, `useUpdateCapitalEntry` y `useDeleteCapitalEntry` (claves bajo `['members']`).
- La lista pide el listado general (`GET /capital`) solo con `capitalEnabled` y pinta el saldo de cada socio (0 si no tiene movimientos).
- El formulario acepta coma o punto y el signo con `parseAmountInput`; la fecha por defecto es la del navegador. Un importe de cero o con más de dos decimales lo rechaza el servidor con `validation.failed`; un saldo negativo, con `capital.negative_balance`.
- En **Mis datos**, `MyDataMemberResponse.capital` es null en asociaciones y cuentas técnicas: la tarjeta no se pinta.
- El tipo de entidad se elige en **Ajustes → Asociación** (`entityKind` en `SettingsResponse`/`SettingsUpdateRequest`). Cambiar de cooperativa a asociación no borra los movimientos: dejan de verse y vuelven si se reactiva.
- **Tests:** `Intl` mete un espacio duro antes del euro; normalízalo (`value.replace(/\u00a0/g, ' ')`) antes de `getByText`.

## Portada pública y acceso a la intranet (tarea 254)

- **Una sola app, dos entradas.** El servidor sirve el mismo `index.html` de `wwwroot/app` en `/` y en `/app` (no hay otra página). `main.tsx` elige el `basename` de React Router por la ruta: `/app…` → `/app`, cualquier otra → `/`. En `/` solo existe la ruta de la portada; el resto de rutas de la intranet no se montan.
- **Con el interruptor apagado, `/` vuelve a redirigir a `/app/`** en `WebAppEndpoints`. El `index.html` de `/` lleva `no-cache` igual que el de `/app`. El service worker tiene scope `/app`, así que no controla `/` y no puede servir una portada vieja; los assets siguen bajo `/app/assets`.
- Los enlaces de la portada a la intranet (`/app/login`, `/app`, `/app/privacy`) son `<a>` normales, no `Link`: son otra entrada de la app y necesitan recargar para cambiar el `basename`.
- **El 401 de `/api/v1/me` en la portada no es una sesión caducada.** `App` no registra el manejador de 401 cuando `publicHome` está activo; si no, el `fetchMe` anónimo mandaría la portada al login. El botón «Acceso socios» usa `useMe` para ir a `/app` con sesión o a `/app/login` sin ella.
- El servidor devuelve el texto en el idioma pedido (`?culture=`) y, si falta, el otro. La portada pide el idioma con `usePublicHome` y `staleTime` de 10 minutos; el texto se pinta con `whitespace-pre-line`, nunca como HTML.
- **Trampa de jsdom:** el `Checkbox` de Radix dentro de un `<form>` monta su input oculto y mide con `ResizeObserver`, que jsdom no tiene; el test revienta con un `Uncaught Exception`. En Ajustes → Portada el checkbox va fuera del formulario (con `disabled` propio) y el estado se envía al guardar.

## Buzón de justificantes (tarea 257)

- En **Caja → Justificantes** (`features/ledger/DocumentsPage.tsx` y `SupportingDocumentsPanel.tsx`) los justificantes con `source: 'Email'` llevan la etiqueta «Por email» (`Documents_Source_Email`) y, al lado, quién lo envió: `uploadedBy` (nombre del socio) o `senderEmail`. El componente compartido es `DocumentOrigin`.
- En **Ajustes → Asociación**, solo con `can('admin')`, va la tarjeta del buzón: lee `GET /api/v1/settings/inbox` con `useInboxStatus()` y traduce `state` (`Disabled`/`Working`/`Error`) y `lastErrorCode` con claves `Inbox_*` de `settings.json`. El estado puede ser `Error` y mostrar `lastErrorAtUtc`; si el buzón está apagado no hay hora de última lectura.
- Tests: casos nuevos en `DocumentsPage.cases.tsx` (etiqueta y remitente) y `AssociationSettingsPage.cases.tsx` (estado funcionando). El mock de Ajustes tiene que responder también a `/api/v1/settings/inbox` porque el usuario de test es Admin.

## Tests

- Vitest + Testing Library con `jsdom`. Los tests están junto al código (`*.test.ts(x)`).
- `renderWithProviders` (`src/test/render.tsx`) inicializa i18n y monta el `QueryClientProvider` y un `MemoryRouter`.
- La API se simula con `installFetch` (`src/test/fetch.ts`), que recibe la `Request`; hay ayudas para JSON, ProblemDetails, respuestas vacías y un socio inventado. **No añadas paquetes de mocking.**
- Al probar el verify, acuérdate de fijar la URL con `window.history.replaceState` y comprobar que el token desaparece.
- **Mutaciones en diálogos:** los avisos y la navegación tras guardar van en el `onSuccess` del `useMutation` (dentro del hook), **no** en el de `mutate(...)`. Si la invalidación desmonta el diálogo, los callbacks de `mutate` se pierden (tarea 240).
- **Límite por test: 15 s** (`vite.config.ts`). Con la máquina cargada, un test de unos 5 s puede pasar a 10: no lo bajes.
- Si tocas un texto, ejecuta el test en los dos idiomas solo cuando el idioma sea parte del comportamiento; el resto, en `es`.

## Tests E2E de React (Playwright)
- Están en `tests/Asocia.E2E/React/` y usan las ayudas de `tests/Asocia.E2E/Support/ReactLogin.cs`. Desde la tarea 242b son el único E2E: cubren login, alta/baja de socio, anonimizar, importar extracto, revisar un ingreso, clasificar, caja, el aviso de privacidad público y la parte móvil.
- Los tests marcados con `ReactFact` se saltan si falta `wwwroot/app`. Antes, ejecuta `npm run build`.
- **No uses `WaitForURLAsync` para esperar las rutas de React.** React Router cambia la URL con `history.replaceState`, y Playwright puede perderlo. Usa `ReactLogin.WaitForPathAsync(page, "/app/...")`, que sondea `window.location.pathname`.

## Carga por partes (tarea 242)

- **Cada pantalla va en su propio trozo.** `App.tsx` declara cada una con `lazyPage(() => import('@/features/…'), 'NombreExportado')` y las rutas van dentro de `Suspense` con `LoadingScreen` de indicador. La portada pública y el login no descargan ninguna pantalla de la intranet. Una pantalla nueva **tiene que** registrarse con `lazyPage`: si se importa arriba se cuela en el trozo inicial, que tiene que seguir por debajo de 300 KB.
- `AppLayout` envuelve el `Outlet` en otro `Suspense`: al cambiar de pantalla la columna se queda y el esqueleto sustituye solo el contenido.
- Si un trozo falla porque acaba de desplegarse una versión nueva, `loadPageChunk` (`src/app/lazyPage.ts`) recarga la página **una vez** y no entra en bucle: deja la marca `asocia.chunkReload` en `sessionStorage` y la borra cuando un trozo vuelve a cargar. Sin almacenamiento no recarga y deja subir el error.
- `vite.config.ts` reparte las librerías en trozos con hash de contenido: `vendor-react`, `vendor-query`, `vendor-radix`, `vendor-i18n`, `vendor-icons` y `locales` (los JSON de `src/locales`, que son datos estáticos). Los trozos que no cambian se reutilizan entre versiones.
- Tests: `src/app/lazyPage.test.tsx` cubre la marca de recarga y el montaje del trozo. Los E2E no cambiaron: ya esperan con `GetByRole`/`WaitForPathAsync`.

## PWA

`vite-plugin-pwa` con `registerType: 'autoUpdate'`. El service worker precachea todos los estáticos, **incluidos todos los trozos** de las pantallas; **no cachea `/api`** y no hay datos para usar sin conexión. Con una versión nueva los trozos viejos desaparecen de la caché, y de ahí la recarga única de `lazyPage`. Los iconos de `public/icons/` son genéricos.

## Socios

- Rutas en `/app`: `/members` y `/members/:id` (`board`: Tesorero, Secretario, Presidente y Admin), `/members/new` y `/members/:id/edit` (`secretary`: Secretario y Admin) y `/members/import` (`admin`). El menú muestra **Socios** a `board`; el botón Importar solo al Admin.
- Todo vive en `src/features/members/`: `api.ts` (consultas y mutaciones; las claves cuelgan de `['members']`), `MemberDetailsPage.tsx`, `MemberFormPage.tsx`, `MemberImportPage.tsx`, `MemberDialogs.tsx` (baja, corrección, reingreso, conversión y anonimización), `format.ts` y `errors.ts`.
- La lista guarda búsqueda, estado y página en la URL (`?search&status&page`). El filtro de estado son botones, no un `Select` de Radix, para que quepa a 390 px y sea fácil de probar. Los formularios usan `<select>` nativo por el mismo motivo; el resto son componentes de `components/ui`.
- El CSV (exportación y ejemplo) se pide con `parseAs: 'blob'` y se descarga con un enlace temporal. La importación sube un `FormData` con `bodySerializer`; el token del preview viaja en la ruta del commit.
- Errores: `MemberApiError` conserva el `ProblemDetails`; `translateApiError` traduce el código y `translateFieldError` los `errors.<campo>`. Los códigos `members.*` y los de validación del módulo están en `common.json` (es y ca).
- El email de solo lectura lo decide `canEditEmail` de la ficha; no se recalcula en el cliente. Las acciones de Secretario se muestran según `useMe` y las de Admin según `canAnonymize` y `canConvertToSystemAccount` de la ficha.
- **Avisos tras una acción que desmonta el diálogo**: el onSuccess pasado a `mutate` no se ejecuta si, al invalidar la caché, la ficha se refresca y desmonta el diálogo (TanStack Query solo llama esos callbacks si el observer sigue suscrito). `useLeaveMember` avisa en el `onSuccess` del propio `useMutation`, que sí se ejecuta; el callback de `mutate` queda solo para cerrar el diálogo. Si otro diálogo puede desaparecer al refrescar, aplica el mismo patrón.
- Tests: `src/features/members/*.test.tsx` simulan `fetch` y cubren datos, vacío, error traducido y cada acción con su endpoint y cuerpo. Los ids, fechas y nombres de los fixtures son inventados.

## Banco

- Rutas en `/app`: `/banking` (movimientos), `/banking/imports`, `/banking/accounts` (con su ficha) y `/banking/reconcile` exigen `treasuryRead`; `/banking/import` exige `treasury`. El menú principal solo lleva a **Banco** y la subnavegación esconde Importar a quien no opera. **Revisar ingresos se consulta** (tarea 253): la ruta, la entrada del menú y `BankingNav` usan `treasuryRead`, y la pantalla esconde confirmar, «no es cuota», ignorar, deshacer, asignar a otro socio y confirmar en bloque sin `treasury`.
- Todo vive en `src/features/banking/`: `api.ts` (consultas y mutaciones; las claves cuelgan de `['banking']`), `MovementsPage.tsx`, `ImportPage.tsx`, `ImportsPage.tsx`, `AccountsPage.tsx`, `AccountPage.tsx`, `ReconcilePage.tsx`, `BankingUi.tsx` (navegación, error, esqueleto y selects), `format.ts` y `errors.ts`.
- **No hay ningún botón para borrar movimientos**, ni en la tabla ni en las tarjetas: la API no tiene ese endpoint. Las acciones de Revisar ingresos son reversibles con **Deshacer**.
- Revisar ingresos guarda el estado final de cada fila en un mapa local (`doneRows`) a partir del `ReconcileDoneResponse`. Confirmar, «no es cuota» e ignorar no recargan la lista entera; deshacer borra ese estado e invalida la consulta para que el ingreso vuelva a salir pendiente. La confirmación masiva sí invalida la lista.
- Los meses de una cuota llegan como `DateOnly` (`2026-10-01`) y los conceptos como `2026-10`; `formatMonth` y `formatConcept` los convierten a «octubre de 2026». `joinMonths` compone la cobertura de varios meses.
- Los errores del módulo se traducen por código: `errors.banking.*` en `common.json` (incluidos `overpayment` y `charge_outside_membership`) y `errors.validation.*` para los códigos por campo de la importación. El error de formato de extracto puede traer `row`; `BankingApiError` lo conserva y la pantalla lo enseña con `Error_Format`.
- La tabla de movimientos y el historial de importaciones se ocultan en el móvil (`hidden md:block`) y dejan paso a tarjetas (`md:hidden`); por eso los tests limitan las búsquedas con `within(table)` o usan `findAllByText`.
- Tests: `src/features/banking/*.test.tsx` simulan `fetch`, cubren datos, vacío, error traducido y cada acción con su endpoint y cuerpo. Los IBAN, nombres, importes y ficheros de los fixtures son inventados.

## Contabilidad y caja (tarea 234)

- Rutas en `/app`: `/ledger` (portada con la subnavegación), `/ledger/cash`, `/ledger/accounts`, `/ledger/categories`, `/ledger/classify`, `/ledger/movements`, `/ledger/rules` y `/ledger/statement`. Todas exigen `treasuryRead` (Treasurer, Secretary, President, Admin), igual que las políticas de la API. El menú tiene una sola entrada, **Contabilidad**; `LedgerNav` enseña todas las secciones y los componentes esconden las acciones a quien no tiene `treasury`.
- Todo vive en `src/features/ledger/`: `api.ts` (claves `ledgerKeys` y hooks), `LedgerUi.tsx` (navegación, error, esqueleto, campos, importes y `ConfirmDialog`), `format.ts` (reutiliza el formato de `banking/format` y añade `parseAmount`), `errors.ts`, una pantalla por fichero y sus tests.
- Endpoints: `/api/v1/cash-accounts` (lista, ficha, alta, edición, `toggle-active`), `/api/v1/cash-entries` (lista con filtros, ficha, alta, edición, borrado, buscador `fee-members` y cobro `fee-payments`), `/api/v1/ledger-categories` (lista, ficha, alta, edición, `toggle-active`), `/api/v1/category-rules` (lista, cambio de categoría y borrado), `/api/v1/ledger-movements` (lista, `pending`, `classify-suggestions`, clasificar, desclasificar, cambiar y quitar categoría) y `/api/v1/account-statement`.
- **Importes de caja con signo**: el formulario pide el importe en positivo y el tipo (entrada/salida) decide el signo; la API siempre recibe positivo para una entrada y negativo para una salida. En un cobro de cuota el importe y la fecha van bloqueados.
- **Clasificar** guarda en memoria las tarjetas ya clasificadas (`doneRows`) y las pinta con **Deshacer** aunque la consulta se invalide y el pendiente desaparezca de la cola. Cambiar de filtro o de página limpia ese estado.
- Los formularios usan **selects nativos** y los diálogos, `Dialog` de Radix. Las tablas se ocultan en el móvil (`hidden md:block`) y dejan paso a tarjetas (`md:hidden`); en el Estado de cuentas las tablas se desplazan dentro de su caja.
- El **Estado de cuentas** está pensado para imprimir: la barra de filtros es `print:hidden`, las secciones `print:break-inside-avoid` y el botón de imprimir abre antes los `<details>` de detalle (`data-print`). Usa el nombre de `usePublicSettings()` y la fecha de hoy del navegador.
- Errores: `LedgerApiError` conserva el `ProblemDetails`; `translateApiError` traduce `errors.ledger.*` y `translateFieldError` los códigos por campo (`errors.validation.*`, con `money_decimals` añadido). No se traduce el `detail`.

## Exportación para la gestoría (tarea 255)

- Ruta `/ledger/export` dentro del bloque `/ledger` (`treasuryRead`) y entrada en el menú como subpágina de Contabilidad/Caja (`ledger:Link_Export`). Todo vive en `features/ledger/ExportPage.tsx` y su caso `ExportPage.cases.tsx`, registrado en `LedgerPages.test.tsx`.
- Las dos descargas son **enlaces directos** (`<Button asChild><a download>`) a `/api/v1/ledger/export` y `/summary`, con `from`, `to` y `culture` (el idioma de i18next, `ca` o `es`). No pasan por `api.GET`: el navegador baja el CSV, igual que el de cuotas.
- Por defecto propone **este año** (1 de enero a hoy). Los atajos son último **trimestre natural cerrado** (el anterior al que corre), año pasado completo y este año. Las fechas se manejan como texto `yyyy-MM-dd`; no se convierten a `Date` locales para no perder un día.
- La pantalla bloquea el rango invertido o de más de dos años y esconde los enlaces (deja los botones desactivados); la API vuelve a validarlo con `ledger.export_range_invalid` / `ledger.export_range_too_long`.


