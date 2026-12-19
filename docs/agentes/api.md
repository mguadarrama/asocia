# Zona: API (/api/v1)

Base de la API para el cliente React. Primero lee [README.md](README.md) y, si tocas sesión o socios, [socios-plataforma.md](socios-plataforma.md).

## Cómo está montada

- `Modules/ApiModule.cs` registra todo (`AddApi()` / `MapApi()`) y `Program.cs` solo lo llama.
- `Api/ApiRoutes.cs`: `endpoints.ApiV1()` crea el grupo `/api/v1`, exige la política `Member` y añade el filtro de antiforgery. Un endpoint anónimo lo dice con `.AllowAnonymous()`.
- `Api/Auth/` y `Api/Settings/` tienen los endpoints de esta oleada.
- `Api/WebAppEndpoints.cs` aloja React en `/app` (fallback a `wwwroot/app/index.html`; 404 si no existe). `/app/assets/*` va con caché larga y `index.html` con `no-cache`, configurado en `AddApi` sobre `StaticFileOptions`.
- El documento OpenAPI se sirve en `/openapi/v1.json`, anónimo, y solo incluye rutas `/api/...` (`OpenApiOptions.ShouldInclude`).
- La cookie sigue siendo `Asocia.Auth` y las políticas son las de `Policies.*`. Los enums de los DTOs se serializan como texto (`JsonStringEnumConverter` en `ConfigureHttpJsonOptions`), solo para la API.
- `ConfigureHttpJsonOptions` fija `NumberHandling = JsonNumberHandling.Strict`: un número **no** se acepta como texto (`"memberId": "5"` da `400 request.invalid`) y OpenAPI lo describe limpio. No lo quites: sin eso, ASP.NET Core marca cada `int` como `["integer","string"]` con `pattern`, y el cliente TypeScript recibe `string | number` en ids e importes.

## Módulos

- Ajustes, roles, privacidad y cola de emails: `/api/v1/settings`, `/api/v1/roles`, `/api/v1/privacy` y `/api/v1/email/outbox` (ficheros `Api/Settings/` y `Api/Email/`).
- Justificantes (tarea 256): `/api/v1/documents` y `/api/v1/documents/{id}...` (fichero `Api/Documents/`; lectura `TreasuryRead`, escrituras `Treasury`).
- Políticas de la tarea 243 (`Policies.*`): `Member` (cualquier sesión), `Treasury` (Treasurer, Admin), `TreasuryRead` (Treasurer, Secretary, President, Admin), `Secretary` (Secretary, Admin), `Board` (los cuatro), `SettingsRead` (President, Admin) y `Admin`. En tesorería **los GET son `TreasuryRead` y las escrituras `Treasury`**; en Ajustes los GET son `SettingsRead` y los cambios y la cola, `Admin`.

## Añadir un módulo

1. DTOs como `record` en `Api/<Modulo>/`, **nunca entidades de EF**. Si el modelo cambia, el contrato se toca a propósito.
2. Endpoints en `Api/<Modulo>/<Modulo>Endpoints.cs`:

```csharp
public static class FeesEndpoints
{
    public static RouteGroupBuilder MapFeesApi(this RouteGroupBuilder api)
    {
        api.MapGet("/fees", ListAsync)
            .WithName("FeesList")            // obligatorio y único: da el nombre al cliente TS
            .WithTags("Fees")                // etiqueta del módulo
            .Produces<FeeListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return api;
    }
}
```

3. Regístralo en `ApiModule.MapApi()` con `endpoints.ApiV1().MapFeesApi()`, o en el `MapFees()` del módulo si ya existe. No dupliques grupos ni políticas: `ApiV1()` ya las pone.
4. Para excepciones de dominio propias, crea un `IApiExceptionTranslator` en `Api/<Modulo>/` y regístralo en el `AddFees()` con `services.AddApiExceptionTranslator<FeesExceptionTranslator>()`. Asígnalo al grupo de rutas del módulo en su `Map...Api()` con `api.WithApiExceptionTranslator<FeesExceptionTranslator>()`: el middleware solo prueba los traductores que llevan los metadatos del endpoint que ha fallado, en orden, y si ninguno reconoce la excepción aplica `request.invalid` (400) o `internal.error` (500). No hay traductores globales: la misma excepción puede dar un código distinto en cada módulo.

## Convenciones de ruta

- `/api/v1/<modulo>/...`, módulo en plural y kebab-case: `/api/v1/fee-charges`, no `/api/v1/FeeCharge`.
- Recursos anidados: `/api/v1/members/{id:int}/fees`.
- Nada de verbos en la ruta si el método HTTP ya lo dice (`POST /fees/{id}/cancel` sí vale cuando es una acción).
- Cada endpoint con `WithName`, `WithTags` y sus `Produces`/`ProducesProblem`: sin eso el cliente generado pierde nombres y tipos.
- Si algún día hace falta paginar, usa `?page=1&pageSize=50` y `{ items, total, page, pageSize }`; documéntalo en el endpoint que lo estrene.

## Errores

Todo error de `/api` es `application/problem+json` con la extensión `code` (inglés, con puntos, estable). Nunca frases traducidas: React traduce el código.

| Código | HTTP | Cuándo |
|---|---|---|
| `auth.required` | 401 | Sin sesión |
| `auth.forbidden` | 403 | Con sesión pero sin el permiso |
| `auth.link_invalid` | 400 | Enlace mágico desconocido, usado, caducado o de un socio de baja |
| `auth.rate_limited` | 429 | Limitador por IP de `login-link` |
| `validation.failed` | 400 | Errores por campo, en `errors` |
| `csrf.invalid` | 400 | Falta el token antiforgery o no vale |
| `request.invalid` | 400 | JSON mal formado |
| `request.too_large` | 413 | El cuerpo supera el límite del endpoint (extracto 8 MiB, logo 2 MiB, CSV de socios 3 MiB) |
| `internal.error` | 500 | Excepción no controlada, sin detalles internos |

- Helpers: `ApiResults.NotFound(code)`, `Conflict(code)`, `Forbidden(code)`, `Unauthorized(code)`, `RateLimited(code)` y `Validation(errors)`.
- Validación: `ApiResults.Validation(new Dictionary<string, string[]> { ["email"] = ["required"] })`. Las claves van en camelCase y los valores son códigos (`required`, `email`, `max_length`…), no textos.
- Un 500 solo deja el detalle en el log; la respuesta nunca lo lleva.
- `ApiAuthorizationResultHandler` propio: en `/api` un rechazo de autorización **no redirige** a login, sale 401/403 con código. En las páginas Razor se mantiene la redirección, ahora al login de React (`/app/login?returnTo=…`).
- `ApiExceptionMiddleware` solo actúa sobre `/api` y solo ve excepciones de los endpoints. Una excepción lanzada antes (por ejemplo, en la localización) no pasa por él.

## CSRF

- `AddAntiforgery` con cabecera `X-XSRF-TOKEN`; las páginas Razor siguen con el campo de formulario.
- `GET /api/v1/auth/csrf` (anónimo) devuelve `{ token }` y deja la cookie antiforgery.
- El filtro del grupo valida el token en `POST`, `PUT`, `PATCH` y `DELETE`. No hay que acordarse en cada endpoint.
- **Después de iniciar o cerrar sesión hay que pedir un token nuevo**: el antiforgery se liga a la identidad y la cookie cambia.

## Sesión

- `POST /api/v1/auth/login-link` responde `202` con cuerpo vacío tanto si el email existe como si no. Solo el email vacío o con formato inválido da `400 validation.failed`.
- `POST /api/v1/auth/verify` consume el enlace y firma la cookie; `Me` = `{ memberId, displayName, email, roles, isSystemAccount }`, con `roles` en `"Treasurer" | "Secretary" | "President" | "Admin"`.
- `POST /api/v1/auth/logout` cierra la sesión (204) y `GET /api/v1/me` devuelve el socio actual.
- El inicio de sesión común está en `Auth/MemberSignInService.cs` y lo usan **la página `Auth/Verify` y la API**. Si cambias duración de la cookie, `LastLoginAtUtc` o claims, cámbialo ahí, no en dos sitios.
- **React es la entrada por defecto; Razor sigue hasta su retirada.** El email del enlace mágico apunta a `/app/auth/verify?token=…` (lo compone `LoginRequestConsumer`), y `AuthSchemes.LoginPath` es `/app/login`, con la ruta de vuelta en `returnTo`. La página `/Auth/Verify` sigue funcionando si se abre a mano con el mismo token (los tests de Razor lo hacen así).

## OpenAPI

- `src/Asocia.Client/openapi/v1.json` es el contrato compartido con la tarea 201. **No se edita a mano.**
- `ApiOpenApiTests` compara `/openapi/v1.json` con ese fichero. Si cambias un endpoint, regénéralo:

```powershell
$env:ASOCIA_UPDATE_OPENAPI="1"; dotnet test --filter "FullyQualifiedName~ApiOpenApiTests"; Remove-Item Env:ASOCIA_UPDATE_OPENAPI
```

```bash
ASOCIA_UPDATE_OPENAPI=1 dotnet test --filter "FullyQualifiedName~ApiOpenApiTests"
```

- El documento no lleva `servers` (la URL cambia en cada instalación) y `ProblemDetails` declara `code` y `errors` mediante un schema transformer.
- Los enums aparecen como `enum` de cadenas; `openapi-typescript` los convierte en uniones de valores.
- Los nombres de `components.schemas` son **el nombre del DTO de .NET** (`MeResponse`, `PublicSettingsResponse`, `FeeListResponse`…). El cliente se refiere a ellos por ese nombre, sin inventar alias en el contrato.
- `ApiNumberSchemaTests` falla si algún esquema del documento declara un tipo numérico que también admite `string` (el síntoma de `AllowReadingFromString`). No añadas DTOs con números como texto para «tolerar» clientes: se corrige en la opción JSON.

## Números, dinero y fechas

- Un `int` sale como `integer` (`format: int32`) y un `decimal` como `number`, sin `pattern`. `decimal` viaja como número JSON con **2 decimales como máximo**; el redondeo y la validación de importes los hace el servidor, no el cliente. Si un DTO lleva dinero, el tipo es `decimal` en el DTO y `number` en TypeScript.
- `DateOnly` sale como `string` con `format: date` (`"2026-01-15"`), nunca como número ni como fecha-hora. Los instantes (`DateTime` UTC) serán `string` con `format: date-time`; para fechas sin hora usa siempre `DateOnly`.
- El test cubre este mapeo generando el esquema de un DTO de prueba (`decimal` + `DateOnly`) por el mismo pipeline de OpenAPI. Si cambias la configuración JSON, se rompe ahí.

## Módulos

- **Fees** (`/api/v1/fee-types`, `/api/v1/fee-charges`, `/api/v1/me/fees`): `Api/Fees/FeesEndpoints.cs`.
  - **Los GET no escriben.** Generar los meses de cuota mensual es `POST /api/v1/fee-charges/ensure-due` (política Treasury, CSRF del grupo, idempotente): crea los meses que falten hasta hoy —y el siguiente por adelantado, igual que `RecurringFeeHostedService`— y devuelve `{ created }`. React lo llama al abrir «Quién debe qué» y «Revisar ingresos»; el trabajo diario sigue en el hosted service. Si el cliente no lo llama, las pantallas funcionan igual: Revisar ingresos enseña el mes sin cargo como cuota virtual y el cargo se crea al confirmar.
- **Email** (`/api/v1/email/outbox`): el campo `lastError` de un fallido es un **código estable** (`smtp.rejected`, `smtp.timeout`, `smtp.auth_failed`, `smtp.unknown`, `email.body_unreadable`), nunca el texto del servidor SMTP ni un email. React lo traduce con `errors.smtp.*` de `common.json`.

## Tests

- Filtro: `FullyQualifiedName~Api`.
- `tests/Asocia.Tests/Api/ApiFixture.cs` es local del módulo (no está en `Support`): base de datos temporal, cliente con cookies, cabecera `X-Test-Member` para autenticación de test y ayudas de CSRF/JSON.
- Los tests de `ApiWebAppTests` usan su propio `wwwroot` temporal (`UseWebRoot`), así que no dependen de que la app de React esté compilada en `src/Asocia.Web/wwwroot/app`.
- Los tests de sesión con cookie usan `realAuthentication: true`; los de permisos usan `IStartupFilter` para montar un endpoint de prueba con otra política. No añadas endpoints de prueba al código de producción.
- Trampas: en tests de autenticación real hay que pedir el CSRF **después** de cada cambio de identidad; y no stubees `IAssociationSettingsProvider` para probar un 500, porque la localización lo usa antes de la API (la excepción no pasa por el middleware de la API). Sustituye el servicio que use el endpoint.
- **Arranque rápido (tarea 261):** `AsociaWebFactory` copia en cada `DataPath` nuevo una plantilla de base de datos ya migrada que se crea una vez por proceso; si el `DataPath` ya tiene `app.db` no la toca (el segundo arranque de un test conserva sus datos). También apaga `ReloadOnChange` de los JSON y el watcher de ficheros estáticos (web root centinela sin `wwwroot`): así no se consumen instancias de inotify. No quites esas piezas. Los tests de migraciones y copias de seguridad no usan la fábrica y siguen con `DatabaseInitializer` real.
- **`EnableRequestDelegateGenerator`** (`Asocia.Web.csproj`) genera los endpoints al compilar. Sin él, cada arranque recompila toda la API en ejecución (la caché de políticas de autorización los recorre todos) y los tests tardan varias veces más. No lo quites.
- **No pongas tests en colecciones sin paralelismo** (`DisableParallelization`) salvo que midan tiempos: los de Caja estaban así y frenaban toda la batería.
- **Matrices de permisos:** cuando una clase solo comprueba 401/403/200 y no cambia datos, implementa `IClassFixture<SharedApiFixture>` (en `Support/`) y usa esa única app en todos los casos; `AddMemberAsync` evita emails repetidos. Los tests que escriben datos siguen creando su `ApiFixture` por caso: nunca compartas estado entre ellos. Los casos de un mismo `Theory` se ejecutan en serie, así que compartir la app es la mayor diferencia.

## Hosting de React

- La app compilada la genera la tarea 201 en `src/Asocia.Web/wwwroot/app/` (ignorado en git). No la subas.
- `/app` y `/app/{**ruta}` devuelven `index.html`; si no existe, 404 (tests y despliegues incompletos).
- **React es la entrada por defecto; Razor sigue hasta su retirada.** `GET /` redirige (302) a `/app/` desde un middleware de `WebAppEndpoints` (no se puede mapear otro `GET /`: la página Index de Razor ya ocupa ese patrón). Las páginas Razor siguen respondiendo en las suyas (`/Members`, `/Fees`, `/Ledger`…) hasta que se borren.

## Módulos

- Socios: `/api/v1/members` en `Api/Members/MembersEndpoints.cs`. Desde la tarea 243: lista, ficha, historial y anonimizar `Board`; exportar `Secretary`; importar y convertir en cuenta técnica `Admin`; el resto de escrituras `Secretary`; `PUT /members/{id}/email` (`Board`, CSRF) solo cambia el email y da 403 `auth.forbidden` en un socio sin cargo si quien llama no es Secretario ni Admin. La ficha devuelve `hasBoardRole` y el código de validación del email de un cargo es `email_requires_board`.
- Inicio: `GET /api/v1/home/summary` (`Api/Home/`) con `IHomeSummaryService` (`Core/Home` + `Infrastructure/Home`). Política `Member`; el servicio rellena un bloque por rol y deja `null` los que la sesión no puede ver (el Presidente no recibe los contadores de socios y el Tesorero no recibe el bloque de secretaría). El bloque `member` es null en las cuentas técnicas. `HomeSummaryService` es un adaptador de lectura (se queda en Infrastructure): reutiliza las lecturas de cuotas, directorio, privacidad (`IPrivacySettingsQueryService`), caja/banco (Estado de cuentas), historial de importaciones (`IBankStatementImportQueryService`) y estado de la cola, y toma «hoy» de `IAssociationClock`; solo consulta la base de datos para ingresos por revisar, movimientos sin clasificar, altas/bajas de 30 días, invitaciones fallidas y la última importación. El endpoint se registra en `Modules/ApiModule.cs` (no en `Program.cs`).
- Banco: `/api/v1/bank-accounts`, `/api/v1/bank-statements`, `/api/v1/bank-movements` y `/api/v1/reconciliation` en `Api/Banking/BankingEndpoints.cs`.
- Caja: `/api/v1/cash-accounts`, `/api/v1/cash-entries`, `/api/v1/ledger-categories`, `/api/v1/category-rules`, `/api/v1/ledger-movements` y `/api/v1/account-statement` en `Api/Ledger/LedgerEndpoints.cs`.
