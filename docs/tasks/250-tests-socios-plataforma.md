# 250 — Reponer los tests de socios, permisos y plataforma

Rama `task/250-tests-socios-plataforma`, que sale de `react`. Zona: `docs/agentes/socios-plataforma.md`. **Solo tests**: si un test destapa un fallo de verdad, no lo arregles; márcalo con `Skip = "BUG: …"` y explícalo en el informe.

## Contexto
La revisión 248 (Codex) encontró estos huecos tras retirar Razor (tarea 242b) y cambiar los permisos (243 y 247). La matriz está en `docs/roles.md`. Los tests antiguos se ven con `git show 2fff74e:<ruta>`.

## Casos que hay que cubrir
1. **403 del socio sin cargo** en todo lo de Socios: alta, edición, baja, cambiar baja, reingreso, invitación individual y a todos, exportación, `import-sample`, `imports/preview`, `imports/{token}/commit`, convertir en cuenta técnica y los GET de formularios (`new`, `edit-form`, `leave-form`, `rejoin-form`). Añádelos al `TheoryData` de `MembersAuthorizationTests`.
2. **Subir el logo** (`PUT /api/v1/settings/logo`, multipart) con Secretario y con Tesorero: 403.
3. **Registro de auditoría** (`GET /api/v1/audit`): 403 para Socio, Secretario y Tesorero; 200 para Presidente y Admin (si `AuditApiTests` ya lo cubre todo, no lo dupliques).
4. **Último acceso:** `LastLoginAtUtc` se guarda (con la hora de `TimeProvider`) al verificar un enlace válido, y no cambia con un enlace caducado, usado o falso.
5. **Importar socios en Windows-1252:** un CSV con acentos (`Núria`, `Martí`, `Peña`) en Windows-1252 pasa por la vista previa y la confirmación y llega a la base de datos con los acentos bien.
6. **Aviso de privacidad personalizado:** un texto guardado con `<script>` y `<b>` vuelve tal cual en `GET /api/v1/privacy-notice`, y `PrivacyNoticePage` lo pinta como texto (Vitest: no hay elemento `script` ni `b` en el DOM).
7. **Logo SVG:** si se acepta SVG, `GET /api/v1/settings/logo` lo sirve con cabeceras que impiden ejecutar scripts (`Content-Security-Policy` con `sandbox` o equivalente, y `X-Content-Type-Options: nosniff`). Si hoy no las pone, test con `Skip = "BUG…"`.
8. **Idioma:** qué idioma se usa sin preferencia guardada (el de la asociación frente al del navegador) y con preferencia guardada. Mira cómo lo resuelve hoy React (`src/i18n*`) y escribe el test de lo que hace; si contradice lo que dicen `AGENTS.md` o `docs/roles.md`, explícalo en el informe.
9. **Límites de los campos:** notas, alias y los demás campos con longitud máxima devuelven el código de validación correcto en la API (alta, edición e importación CSV).

## Ficheros que puede tocar
`tests/Asocia.Tests/**` (salvo `Banking`, `Fees` y `Ledger`), `src/Asocia.Client/src/**/*.test.ts(x)` y `*.cases.tsx` de `features/{members,settings,privacy,auth}` y de `src/i18n*`, `docs/agentes/socios-plataforma.md`.

## Terminada cuando
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Members|FullyQualifiedName~Settings|FullyQualifiedName~Auth|FullyQualifiedName~Audit|FullyQualifiedName~Privacy"` en verde (salvo los `Skip = "BUG…"`, que van en el informe).
- `npm test` en verde en `src/Asocia.Client`.
- Todo en commits. Sin push ni merges.
