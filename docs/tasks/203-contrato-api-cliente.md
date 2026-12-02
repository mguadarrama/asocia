# 203 — Alinear el contrato OpenAPI con el cliente React

Rama `task/203-contrato-api-cliente`, que sale de `react`. Es una tarea corta: va antes de la oleada 2 (API por módulo).

## Problema
Al integrar las tareas 200 (API) y 201 (cliente) aparecieron dos fallos:

1. **Los números salen como `string | number`.** En el `openapi/v1.json` que genera .NET, los enteros (por ejemplo `memberId`) llevan `pattern` y el tipo `["integer","string"]`, porque la serialización JSON de ASP.NET Core admite por defecto leer números desde texto (`JsonNumberHandling.AllowReadingFromString`). Así, en TypeScript todos los ids e importes quedan como `string | number`.
2. **Los nombres de los esquemas no coinciden.** El cliente usa `components['schemas']['Me']` y `['PublicSettings']` (en `src/api/me.ts` y `src/api/settings.ts`), pero la API los llama `MeResponse` y `PublicSettingsResponse`. Por eso, si se regenera `schema.d.ts`, `npm run build` falla.

## Qué hay que hacer
1. En la configuración JSON de la API, pon `NumberHandling = JsonNumberHandling.Strict` en las opciones de JSON de las Minimal APIs (`ConfigureHttpJsonOptions` en `ApiModule.cs`). Así los enteros y decimales salen en OpenAPI como `integer` o `number`, sin `pattern`.
   - Comprueba que el dinero (`decimal`) sale como `number`. Documenta en `docs/agentes/api.md` cómo viaja el dinero: número JSON con 2 decimales como máximo, y el redondeo lo valida el servidor.
   - Comprueba también que las fechas `DateOnly` salen como `string` con `format: date`. Documéntalo.
2. Regenera `src/Asocia.Client/openapi/v1.json` con `ASOCIA_UPDATE_OPENAPI=1` y el test de OpenAPI (ver `docs/agentes/api.md`).
3. En el cliente, ejecuta `npm run api:gen` y cambia `me.ts` y `settings.ts` para usar `MeResponse` y `PublicSettingsResponse`. En `docs/agentes/frontend.md`, deja como convención que los tipos se toman de `components['schemas'][...]` con el nombre del DTO de .NET.
4. Añade un test en `tests/Asocia.Tests/Api/` que falle si algún esquema del documento OpenAPI tiene una propiedad numérica que admite `string`. Así no vuelve a pasar cuando cada módulo añada sus DTO.

## Ficheros que puedes tocar
`src/Asocia.Web/Modules/ApiModule.cs`, `src/Asocia.Web/Api/**`, `tests/Asocia.Tests/Api/**`, `src/Asocia.Client/openapi/v1.json`, `src/Asocia.Client/src/api/**`, `docs/agentes/api.md` y `docs/agentes/frontend.md`.

## Ficheros que NO puedes tocar
Todo lo demás. No hagas push ni merges.

## Terminada cuando
- `dotnet build` termina sin avisos.
- Pasa `dotnet test --filter "FullyQualifiedName~Api|FullyQualifiedName~Auth"`.
- En `src/Asocia.Client` pasan `npm run build`, `npm test` y `npm run check:colors`.
- Todo está en commits.
