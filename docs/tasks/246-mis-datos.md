# 246 — Mis datos: el socio ve y descarga sus datos (RGPD)

Rama `task/246-mis-datos`, que sale de `react`. Zona: `docs/agentes/socios-plataforma.md` y `docs/agentes/frontend.md`.

## Objetivo
Cada persona que entra ve sus datos personales y los puede descargar (derecho de acceso y portabilidad, RGPD). Ver `docs/roles.md`.

## Hay que hacer
1. **Servidor** (`Policies.Member`, solo la propia persona; el id sale de la sesión, nunca de la URL):
   - `GET /api/v1/me/profile`: número de socio, nombre, apellidos, alias si lo hay, email, teléfono y los demás datos personales que guarda la ficha, fecha de alta, fecha y motivo de baja si los hay, roles, y la fecha del último acceso. Para una cuenta técnica, lo que tenga (sin número de socio).
   - `GET /api/v1/me/export`: un fichero JSON (`Content-Disposition: attachment`, nombre `mis-datos-<fecha>.json`) con todo lo anterior, sus cuotas (pagadas y pendientes, con sus pagos), su historial de cambios y los emails que se le han enviado (fecha, asunto y estado, sin el cuerpo). Sin datos de otras personas: si el historial guarda quién hizo el cambio, pon solo el rol, no el nombre.
   - La lógica en un servicio (`IMemberDataExportService` en `Core/Members`, implementación en `Infrastructure/Members`); el endpoint fino en `Api/Members/` o `Api/Auth/` junto a `/me`.
   - Regenera el OpenAPI y el cliente.
2. **React:** página `/my-data` en `src/features/me/` (o `features/members/MyDataPage.tsx`):
   - los datos en una lista clara, legible en móvil;
   - botón **Descargar mis datos** (JSON);
   - una nota: «Para corregir tus datos, escribe a <email de contacto>» con el email de contacto de la asociación (de los ajustes públicos) y un enlace al aviso de privacidad.
   - Añade la ruta en `App.tsx` (cualquier sesión). La entrada del menú la pone la tarea 244: no toques `navigation.ts`.
   - Traducciones en `src/locales/{es,ca}/` (fichero del módulo).
3. **Tests:**
   - xUnit: un socio solo recibe sus datos; el export no lleva datos de otros socios; una cuenta técnica funciona; sin sesión, 401.
   - Vitest: la página pinta los datos y el botón descarga.

## Ficheros que puede tocar
`src/Asocia.Core/Members/**`, `src/Asocia.Infrastructure/Members/**`, `src/Asocia.Web/Api/{Members,Auth}/**`, `src/Asocia.Web/Modules/MembersModule.cs`, `src/Asocia.Client/src/{api,features/me,features/members,locales}/**`, `src/Asocia.Client/src/App.tsx` (solo la ruta), `tests/Asocia.Tests/Members/**`, las notas de zona.

## No puede tocar
Políticas, menú, migraciones.

## Terminada cuando
- `dotnet build` sin avisos y `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Members"` en verde.
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- Todo en commits. Sin push ni merges.
