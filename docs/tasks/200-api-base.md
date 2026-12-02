# 200 — Base de la API (/api/v1)

Oleada 0 de la migración a API + React (ver AGENTS.md, sección 2: «Interfaz» y «Login en la API»). Rama `task/200-api-base`, que sale de `react`. Va en paralelo con la tarea 201 (cliente React), que usa el contrato de esta tarea.

## Objetivo
Dejar lista la infraestructura común de la API para que cada módulo solo tenga que añadir sus endpoints: grupo `/api/v1`, OpenAPI, errores con código, autenticación con cookie (sin redirecciones), protección CSRF, login con enlace mágico por API y el alojamiento de la app de React en `/app`.

## Qué hay que hacer

### 1. OpenAPI y grupo /api/v1
- Añade `Microsoft.AspNetCore.OpenApi` (aprobado) en `Directory.Packages.props` y en `Asocia.Web.csproj`.
- Nuevo `Modules/ApiModule.cs` con `AddApi()` y `MapApi()`. `Program.cs` solo los llama (una línea cada uno).
- `MapApi()` crea el grupo `/api/v1` y expone una forma de que cada módulo registre sus endpoints, por ejemplo una extensión `RouteGroupBuilder ApiV1(this IEndpointRouteBuilder)` o un `MapGroup` compartido. Documenta en `docs/agentes/api.md` cómo se añade un módulo.
- El documento OpenAPI se sirve en `/openapi/v1.json` (anónimo; la app es open source). Cada endpoint lleva nombre de operación (`WithName`), etiqueta del módulo (`WithTags`) y tipos de respuesta, para que el cliente TypeScript generado tenga buenos nombres.
- **Fichero del contrato:** un test de xUnit pide `/openapi/v1.json` y lo compara con `src/Asocia.Client/openapi/v1.json` (guardado con formato estable: JSON indentado, saltos `\n`). Si la variable de entorno `ASOCIA_UPDATE_OPENAPI=1` está puesta, el test escribe el fichero en vez de comparar. Crea ese fichero con esta tarea. Explica en `docs/agentes/api.md` cómo regenerarlo.

### 2. Errores con código (ProblemDetails)
- `AddProblemDetails()`. Todos los errores de `/api` salen como `application/problem+json` con una extensión `code` (texto estable, en inglés, con puntos: `auth.link_invalid`, `validation.failed`, `csrf.invalid`, `internal.error`…). **Nunca frases traducidas**: las traduce React.
- Errores de validación: 400, `code = "validation.failed"` y `errors: { "<campo en camelCase>": ["<código>", …] }` con códigos (`required`, `email`, `max_length`…).
- Excepción no controlada en `/api`: 500, `code = "internal.error"`, sin detalles internos (en desarrollo puede ir el detalle en el log, no en la respuesta).
- Un helper (`ApiResults` o similar en `Api/`) para que los módulos devuelvan `NotFound(code)`, `Conflict(code)`, `Forbidden(code)`, `Validation(errors)` sin repetir código.
- Un mecanismo para que cada módulo traduzca **sus** excepciones de dominio con código (las que ya existen, como `ReconciliationException`, `CategorizationException`, `MemberAnonymizationException`…) a ProblemDetails, sin que esta tarea toque esos módulos. Por ejemplo, un registro de «traductores» de excepciones. Esta tarea solo lo deja preparado y lo prueba con una excepción de test.

### 3. Autenticación en /api
- Misma cookie `Asocia.Auth` y mismas políticas (`Policies.*`). No cambies el comportamiento de las páginas Razor.
- Para rutas que empiezan por `/api`: sin sesión → **401** (ProblemDetails `auth.required`); sin permiso → **403** (`auth.forbidden`). Nunca redirección a la página de login.
- Por defecto, todo el grupo `/api/v1` exige la política `Member`; los endpoints anónimos lo indican expresamente.

### 4. CSRF (antiforgery por cabecera)
- `AddAntiforgery` con cabecera `X-XSRF-TOKEN`.
- `GET /api/v1/auth/csrf` (anónimo): devuelve `{ "token": "..." }` (y deja la cookie de antiforgery que haga falta).
- Todas las peticiones a `/api` con método que cambia datos (POST, PUT, PATCH, DELETE) validan el token de la cabecera. Si falta o no vale: 400 con `code = "csrf.invalid"`. Hazlo con un filtro en el grupo, no endpoint por endpoint.
- Test: POST sin cabecera → `csrf.invalid`; con el token → pasa.

### 5. Login por API (enlace mágico)
Reutiliza `IMagicLinkService`, `LoginRequestQueue` y las mismas reglas que las páginas `Auth/Login` y `Auth/Verify`. Saca la lógica común de inicio de sesión (consumir el token, marcar `LastLoginAtUtc`, leer roles, crear el principal y hacer `SignInAsync` con la duración configurada) a un servicio en `src/Asocia.Web/Auth/` que usen **a la vez** la página Verify y la API. La página Verify sigue funcionando igual (sus tests en verde).

Endpoints (contrato que usa la tarea 201; respeta nombres y formas):

| Método y ruta | Acceso | Petición | Respuesta |
|---|---|---|---|
| `GET /api/v1/auth/csrf` | anónimo | — | `200 { token: string }` |
| `POST /api/v1/auth/login-link` | anónimo, con el mismo limitador por IP que la página de login (al rechazar: 429 con `code = "auth.rate_limited"`, nunca redirección) | `{ email: string }` | `202` sin cuerpo, **siempre igual** exista o no el email (no se puede averiguar quién es socio) |
| `POST /api/v1/auth/verify` | anónimo | `{ token: string }` | `200 Me` e inicia sesión con la cookie; si no vale: 400 `auth.link_invalid` |
| `POST /api/v1/auth/logout` | sesión | — | `204` y cierra la sesión |
| `GET /api/v1/me` | sesión | — | `200 Me` |
| `GET /api/v1/settings/public` | anónimo | — | `200 { associationName: string, shortName: string \| null, defaultCulture: "es" \| "ca", hasLogo: boolean }` |

`Me` = `{ memberId: number, displayName: string, email: string, roles: ("Treasurer"\|"Secretary"\|"President"\|"Admin")[], isSystemAccount: boolean }`.

- El enlace del email **no cambia** en esta tarea (sigue apuntando a `/Auth/Verify`). Cuando React sustituya al login de Razor se cambiará a `/app/auth/verify`.
- La respuesta del login nunca revela si el email existe, igual que la página.

### 6. Alojar la app de React en /app
- La app compilada vive en `src/Asocia.Web/wwwroot/app/` (lo genera la tarea 201; está en `.gitignore`).
- Las rutas `/app` y `/app/{**ruta}` que no sean un fichero existente devuelven `wwwroot/app/index.html` (para el enrutado de React). Si `index.html` no existe (por ejemplo, en los tests), 404.
- `index.html` se sirve con `Cache-Control: no-cache`; los ficheros con hash de `/app/assets/` pueden ir con caché larga.
- No cambies la página de inicio `/` ni las páginas Razor: conviven hasta el final de la migración.

### 7. Documentación
- Nuevo `docs/agentes/api.md` (notas de zona para los workers que añadirán endpoints): cómo se registra un módulo, convenciones de rutas (`/api/v1/<modulo>/...`, plural, kebab-case), códigos de error, autorización por política, CSRF, DTOs (records en `Api/<Modulo>/`, nunca entidades de EF), paginación si la añades, y cómo regenerar `openapi/v1.json`.
- Añade la entrada en `docs/agentes/README.md`.

## Ficheros que puedes tocar
`Directory.Packages.props`, `src/Asocia.Web/Asocia.Web.csproj`, `Program.cs` (solo las dos llamadas), `Modules/ApiModule.cs` (nuevo), `Modules/AuthModule.cs` y `Modules/PlatformModule.cs` (solo lo necesario para los puntos 3, 4 y 5: eventos de la cookie para `/api`, rechazo del limitador para `/api`, antiforgery), `src/Asocia.Web/Api/**` (nuevo), `src/Asocia.Web/Auth/**`, `Pages/Auth/Verify.cshtml.cs` (solo para usar el servicio común), `src/Asocia.Client/openapi/v1.json` (solo ese fichero), `docs/agentes/api.md`, `docs/agentes/README.md`, y tests nuevos en `tests/Asocia.Tests/Api/`.

## Ficheros que NO puedes tocar
Migraciones y modelo de datos, Core e Infrastructure (salvo que necesites leer algo; si crees que hay que cambiarlos, pregunta), el resto de páginas Razor, el resto de `src/Asocia.Client`, `tests/*/Support`, Dockerfile, CI y AGENTS.md. No hagas push ni merges.

## Terminada cuando
- `dotnet build` sin avisos.
- Pasa `dotnet test --filter "FullyQualifiedName~Api|FullyQualifiedName~Auth|FullyQualifiedName~Shared|FullyQualifiedName~Persistence"`. Tests nuevos al menos para: 401/403 sin redirección, CSRF, los seis endpoints (incluido que `login-link` responde igual con un email que no existe), ProblemDetails de validación y de error interno, traductor de excepciones de módulo, fallback de `/app` y la comparación del OpenAPI.
- Todo en commits (mensajes en castellano), incluidas las notas.
