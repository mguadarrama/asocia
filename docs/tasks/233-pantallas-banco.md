# 233 — Pantallas de React: Banco

Oleada 3 de la migración a API + React. Rama `task/233-pantallas-banco`, que sale de `react`. **Solo React** (`src/Asocia.Client`): no toques nada de .NET.

## Antes de empezar
Lee AGENTS.md (secciones 2, 4, 5 y 6), **`docs/agentes/frontend.md`** (convenciones obligatorias), `docs/agentes/api.md` (errores y códigos), `docs/roles.md` (quién ve qué) y las notas de zona del módulo. **Mira cómo es hoy cada pantalla en Razor** (`src/Asocia.Web/Pages/...` y su `.cshtml`): las pantallas de React tienen que hacer lo mismo, aunque con mejor experiencia de uso.

## Qué hay que hacer
Todas las pantallas de `Pages/Banking`, con la API de la tarea 223 (`/api/v1/bank-accounts`, `/bank-statements`, `/bank-movements` y `/reconciliation`). Roles: Tesorería (Treasurer, President, Admin), igual que las políticas de la API.
- **Revisar ingresos** (`/app/banking/reconcile`): **es la pantalla más importante del tesorero; cuida especialmente la experiencia de uso**:
  - los ingresos pendientes, cada uno con su sugerencia (socio y meses) y su puntuación;
  - confirmar con un toque;
  - cambiar el socio con un buscador (`/reconciliation/{id}/members`) y elegir las cuotas o los meses;
  - marcar «no es una cuota» e ignorar;
  - deshacer;
  - confirmar todos los que tienen una sugerencia fiable, con confirmación previa;
  - avisos claros de exceso y de mes fuera del periodo de alta, con sus códigos traducidos;
  - tras confirmar, la fila pasa a su estado final sin recargar toda la lista (la API devuelve ese estado);
  - en el móvil, una tarjeta por ingreso, con las acciones grandes y fáciles de pulsar.
- **Movimientos** (`/app/banking`): una tabla con filtros (cuenta, tipo, estado, texto y fechas), paginación y los totales de lo filtrado. **No hay ningún botón para borrar movimientos.**
- **Importar extracto** (`/app/banking/import`): la cuenta, el fichero `.xls` y las fechas «desde» y «hasta» opcionales; el resultado (cuántos importados y cuántos repetidos) o el error de formato traducido, con la fila si la API la devuelve.
- **Historial de importaciones** y **cuentas bancarias**: la lista con el IBAN enmascarado, renombrar una cuenta y su ficha con el IBAN completo.

## Reglas de las pantallas
- **Móvil primero:** a 390 px de ancho, todo se puede usar sin hacer scroll horizontal de la página. Las tablas pasan a tarjetas en el móvil, o se desplazan dentro de su caja.
- Usa los componentes de `src/components/ui` y los colores del tema. **Nada de colores escritos a mano** (`npm run check:colors`).
- **Textos:** del namespace `banking` (ya importados del `.resx`) y de `common`. Si falta un texto, añádelo en **es y ca**.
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
`src/Asocia.Client/src/features/banking/**`, `src/Asocia.Client/src/locales/{es,ca}/banking.json`, `src/Asocia.Client/src/locales/{es,ca}/common.json` (solo para añadir claves), `src/Asocia.Client/src/app/App.tsx` y `src/Asocia.Client/src/app/navigation.ts` (solo tus rutas y entradas), y `docs/agentes/frontend.md` (una sección breve sobre tu módulo).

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
- Si Orca no responde, deja el informe en `TASK-233-INFORME.md`, sin commit.
