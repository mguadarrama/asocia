# 259 — Proteger el email y el teléfono de la portada de los robots

Rama `task/259-contacto-portada-sin-robots`, que sale de `react`. Zona: `docs/agentes/socios-plataforma.md`. **Sin migración. Sin dependencias nuevas.**

## Contexto
La portada pública (tarea 254) pinta el email y el teléfono de contacto como enlaces `mailto:` y `tel:`, y `GET /api/v1/public/home` (anónimo) los devuelve en el JSON. Los robots que recogen emails para mandar spam ejecutan JavaScript o leen la API directamente, así que hoy los encuentran. Decisión: **mostrarlos solo cuando una persona pulsa un botón**, y la petición que los da tiene límite por IP. Más adelante habrá un formulario de contacto (fase 5); esta tarea no lo hace.

## Hay que hacer
1. **API pública:**
   - `GET /api/v1/public/home` deja de devolver el email y el teléfono. En su lugar devuelve dos booleanos (`hasContactEmail`, `hasPhone`). La dirección postal se sigue devolviendo (no es un objetivo de spam).
   - Endpoint nuevo, anónimo: `POST /api/v1/public/contact/reveal` que devuelve `{ email, phone }` (los que estén configurados). Es `POST` para que no lo sigan los rastreadores que solo hacen `GET` y para que no se quede en cachés. Respuesta con `Cache-Control: no-store`. No necesita antiforgery (es anónimo y no cambia nada), pero sí:
   - **Límite por IP** con el `RateLimiter` que ya usa el login (`AuthModule`): una política nueva, por ejemplo 10 peticiones cada 10 minutos por IP; al pasarse, `429` con código. La política se registra en el módulo de la portada o en `SettingsModule`, sin tocar la del enlace mágico.
   - Si la portada está apagada (`PublicHomeEnabled = false`), el endpoint devuelve `404` con código.
2. **React (`features/public`):**
   - En lugar del email y del teléfono, un botón «Mostrar email y teléfono» (o uno por dato, como quede mejor). Al pulsarlo llama al endpoint y pinta los enlaces `mailto:` y `tel:` como ahora.
   - Sin el email en el HTML ni en el JS hasta que se pulsa. Error `429` → mensaje «Demasiadas peticiones, prueba más tarde».
   - Textos en ca y es (`locales/<ca|es>/public.json`).
3. **OpenAPI** y cliente generado (`npm run api:gen`).
4. **Doc:** una línea en las notas de zona y en `docs/despliegue.md` (o la guía de uso) diciendo que el contacto se muestra al pulsar, y que el formulario de contacto está pendiente.

## Ficheros que puede tocar
`src/Asocia.Web/Api/Public/**`, `src/Asocia.Web/Modules/SettingsModule.cs` (o un módulo de la portada nuevo, registrado como los demás), `openapi/v1.json` y el cliente generado, `src/Asocia.Client/src/{features/public,locales}/**`, `tests/Asocia.Tests/Api/Public/**`, `tests/Asocia.E2E/React/ReactPublicHomeTests.cs`, `docs/despliegue.md`, las notas de zona.

## No puede tocar
La política de límite del enlace mágico, `AssociationSettings` ni las migraciones.

## Terminada cuando
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Public|FullyQualifiedName~OpenApi"` en verde, con tests de: `public/home` ya no lleva email ni teléfono (comprobado sobre el JSON crudo), `reveal` los devuelve, `no-store`, `404` con la portada apagada y `429` al pasar el límite.
- E2E de la portada actualizado (el email no está en la página hasta pulsar; después sí).
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- Todo en commits. Sin push ni merges.
