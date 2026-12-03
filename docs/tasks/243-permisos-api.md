# 243 — Permisos de la API según la matriz nueva

Rama `task/243-permisos-api`, que sale de `react` (con la 242b ya integrada: no hay Razor). Zona: `docs/agentes/socios-plataforma.md`, `docs/agentes/tesoreria.md` y `docs/agentes/api.md`.

## Objetivo
Aplicar en el servidor la matriz de **`docs/roles.md`** (léela entera; es la fuente de verdad). Mínimo privilegio. Solo servidor: React es la tarea 244.

## Políticas (`src/Asocia.Web/Auth/Policies.cs` y `Modules/PlatformModule.cs`)
| Política | Roles |
|---|---|
| `Member` | cualquier sesión (igual que hoy) |
| `Treasury` (operar tesorería) | Treasurer, Admin |
| `TreasuryRead` (consultar tesorería) | Treasurer, Secretary, President, Admin |
| `Secretary` (operar socios) | Secretary, Admin |
| `Board` | Treasurer, Secretary, President, Admin |
| `SettingsRead` | President, Admin |
| `Admin` | Admin |

El Presidente deja de estar en `Treasury` y en `Secretary`.

## Endpoints
- **Banking, Fees (Junta) y Ledger:** todos los GET → `TreasuryRead`; todo lo que cambia datos (POST, PUT, DELETE, `ensure-due`, importar, emparejar, clasificar, cobrar…) → `Treasury`. El Estado de cuentas → `TreasuryRead`. Lo de `/me` y Mis cuotas sigue en `Member`.
- **Members:**
  - lista, ficha, historial y «al corriente de pago» → `Board`;
  - alta, edición, baja, cambiar baja, reingreso, invitaciones y sus formularios → `Secretary`;
  - **exportar** (`GET /members/export`) → `Secretary` (la exportación mínima y su registro son de la 247; aquí solo el permiso);
  - **importar** (`import-sample`, `imports/preview`, `imports/{token}/commit`) → `Admin`;
  - **anonimizar** → `Board`, igual con la marca «a petición del exsocio». Sigue pidiendo confirmar con el número de socio (si la API no lo pide aún, añade `confirmMemberNumber` al cuerpo y valida que coincide: código `member_number_mismatch`);
  - convertir en cuenta técnica → `Admin`.
- **Cambiar el email de una persona con cargo:**
  - Nuevo endpoint `PUT /api/v1/members/{id}/email` (`Board`, con CSRF) que solo cambia el email. Si el socio **no** tiene cargo, responde 403 salvo que quien llama tenga `Secretary`/`Admin` (para los demás socios el email se cambia con la edición normal).
  - En la edición normal (`PUT /members/{id}`, `Secretary`), el Secretario ya puede cambiar el email de alguien con cargo.
  - Adapta la regla `MemberRuleCode.EmailRequiresAdmin` (hoy en `MemberRegistryService` y `IMemberRegistryService`): pasa a ser «solo un cargo de la Junta o el Admin». Renómbrala a `EmailRequiresBoard` y su código de API a `email_requires_board`.
  - La ficha (`GET /members/{id}`) devuelve `hasBoardRole` (si la persona tiene algún rol de Treasurer, Secretary, President o Admin). En React (`src/Asocia.Client/src/features/members/`), el botón «Cambiar email» (de la tarea 244) solo se enseña si `hasBoardRole`, o si quien mira tiene `secretary`; y la llamada `PUT /members/{id}/email` escrita a mano con `TODO(243)` pasa a usar el cliente generado. Es lo único de React que toca esta tarea.
  - El historial guarda quién lo cambió (ya lo hace el historial: compruébalo). El aviso al email antiguo es de la 247.
- **Settings:**
  - `GET /settings`, `GET` de roles y `GET` de privacidad → `SettingsRead`;
  - todos los cambios, la cola de emails y su reintento → `Admin`.
- Regenera el documento OpenAPI y el cliente de React si cambian rutas o DTO.

## Tests (`tests/Asocia.Tests/`)
- **Un test por cada «no puede» de la matriz**, que comprueba el 403 (agrúpalos en tests con `[Theory]` por módulo: rol × endpoint). Incluye como mínimo: Presidente no importa/empareja/clasifica/cobra/da de alta/edita ajustes/asigna roles/ve la cola; Secretario no opera tesorería; Tesorero no edita socios ni exporta; nadie salvo Admin importa socios; Socio sin cargo recibe 403 en todo lo de la Junta.
- Un test de «sí puede» para cada consulta nueva (S y P leen tesorería, P lee ajustes, T y P cambian el email de un cargo y anonimizan).

## Ficheros que puede tocar
`src/Asocia.Web/**`, `src/Asocia.Core/Members/**` y `src/Asocia.Infrastructure/Members/**` (solo lo de la regla del email y la confirmación al anonimizar), `src/Asocia.Client/src/api/**` (solo regenerar), `src/Asocia.Client/src/features/members/**` (solo lo del email), `tests/Asocia.Tests/**`, las notas de zona.

## No puede tocar
El resto de React (`App.tsx`, `navigation.ts`, otras pantallas), migraciones.

## Terminada cuando
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Members|FullyQualifiedName~Fees|FullyQualifiedName~Banking|FullyQualifiedName~Ledger|FullyQualifiedName~Settings|FullyQualifiedName~Api|FullyQualifiedName~Auth"` en verde.
- En `src/Asocia.Client`: `npm run build` y `npm test` en verde.
- Todo en commits. Sin push ni merges.
