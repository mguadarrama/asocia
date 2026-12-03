# 234 — Pantallas de React: Contabilidad y caja

Oleada 3 de la migración a API + React. Rama `task/234-pantallas-caja`, que sale de `react`. **Solo React** (`src/Asocia.Client`): no toques nada de .NET.

## Antes de empezar
Lee AGENTS.md (secciones 2, 4, 5 y 6), **`docs/agentes/frontend.md`** (convenciones obligatorias), `docs/agentes/api.md` (errores y códigos), `docs/roles.md` (quién ve qué) y las notas de zona del módulo. **Mira cómo es hoy cada pantalla en Razor** (`src/Asocia.Web/Pages/...` y su `.cshtml`): las pantallas de React tienen que hacer lo mismo, aunque con mejor experiencia de uso.

## Qué hay que hacer
Todas las pantallas de `Pages/Ledger`, con la API de la tarea 224 (`/api/v1/cash-accounts`, `/cash-entries`, `/ledger-categories`, `/ledger-movements`, `/category-rules` y `/account-statement`). Roles: Tesorería (Treasurer, President, Admin) en todo, salvo el **Estado de cuentas**, que puede ver toda la Junta (Board), igual que las políticas de la API.
- **Caja** (`/app/ledger/cash`):
  - los apuntes de la cuenta de caja, con el saldo;
  - añadir un apunte de entrada o salida con su categoría (el importe viaja con signo, como dice la API);
  - **cobrar una cuota en efectivo**: elegir el socio (`/cash-entries/fee-members`) y su cuota;
  - editar y borrar un apunte, con confirmación;
  - **el nombre del socio** sale de la ficha, como devuelve la API.
- **Cuentas de caja:** lista, alta, edición, y activar o desactivar.
- **Categorías:** lista, alta, edición, y activar o desactivar.
- **Clasificar movimientos** (`/app/ledger/classify`): los movimientos del banco que no son cuotas y están pendientes, con la categoría sugerida y la acción de clasificarlos uno a uno o aplicar todas las sugerencias, más desclasificar. **En el móvil, rápido y cómodo**, como Revisar ingresos.
- **Movimientos clasificados:** con filtros, para cambiar la categoría o quitarla.
- **Reglas aprendidas:** lista, cambiar la categoría y borrar.
- **Estado de cuentas** (`/app/ledger/statement`): los mismos filtros (año, año anterior y últimos 12 meses) y los mismos totales que la página Razor, en un formato **pensado para leer y para imprimir** (añade `@media print` con clases de Tailwind `print:`). Usa el nombre de la asociación de `/api/v1/settings/public` y la fecha de hoy.
- **En el menú,** una entrada «Contabilidad» con subnavegación interna, como hace Banco. **No dupliques** `TREASURY_ROLES`: impórtalo de `@/features/banking/types`.

## Reglas de las pantallas
- **Móvil primero:** a 390 px de ancho, todo se puede usar sin hacer scroll horizontal de la página. Las tablas pasan a tarjetas en el móvil, o se desplazan dentro de su caja.
- Usa los componentes de `src/components/ui` y los colores del tema. **Nada de colores escritos a mano** (`npm run check:colors`).
- **Textos:** del namespace `ledger` (ya importados del `.resx`) y de `common`. Si falta un texto, añádelo en **es y ca**.
- **Errores de la API:** con `translateApiError` y `translateFieldError`. Añade a `common.json` (es y ca), bajo `errors`, los códigos del módulo que use la pantalla (están en `docs/agentes/api.md` y en las notas de zona).
- **Datos:** TanStack Query, con claves por recurso. Después de cada acción, invalida lo que haya cambiado.
- **Estados:** carga (`skeleton`), vacío, error con reintento y acción en curso (botón desactivado).
- **Acciones destructivas o irreversibles** (anular, dar de baja, anonimizar, borrar): diálogo de confirmación con el mismo texto de aviso que la página Razor.
- **Permisos:** las rutas con `RequireRole` y los mismos roles que la política de la API. El menú (`src/app/navigation.ts`) solo muestra lo que el socio puede ver.
- **El cliente de la API es generado.** Si falta un endpoint o un campo, **no lo inventes**: para y pregunta con `ask`.

## Tests (Vitest + Testing Library)
- Por pantalla, como mínimo:
  - pinta los datos de una respuesta simulada;
  - el estado vacío;
  - un error de la API traducido;
  - cada acción llama al endpoint correcto con el cuerpo correcto.
- Simula `fetch` como en los tests que ya hay. Datos inventados.

## Ficheros que puedes tocar
`src/Asocia.Client/src/features/ledger/**`, `src/Asocia.Client/src/locales/{es,ca}/ledger.json`, `src/Asocia.Client/src/locales/{es,ca}/common.json` (solo para añadir claves), `src/Asocia.Client/src/app/App.tsx` y `src/Asocia.Client/src/app/navigation.ts` (solo tus rutas y entradas), y `docs/agentes/frontend.md` (una sección breve sobre tu módulo).

## Ficheros que NO puedes tocar
Todo .NET, `src/api/schema.d.ts` y `openapi/v1.json`, `src/components/ui` (si necesitas un componente nuevo de shadcn, pregunta), `package.json` y otros `features/*`. No hagas push ni merges.

## Terminada cuando
- En `src/Asocia.Client` pasan `npm run build` (sin errores de TypeScript), `npm test` y `npm run check:colors`.
- Todo está en commits, en castellano.

## Informe (worker_done)
- El hash del último commit.
- La lista de pantallas y rutas, con sus roles.
- Los endpoints que usa cada una.
- Lo que no se ha podido hacer, y por qué.
- Si Orca no responde, deja el informe en `TASK-234-INFORME.md`, sin commit.
