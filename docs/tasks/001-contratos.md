# 001 · Contratos compartidos y migración `Initial`

- **Fase:** 1 · **Módulo:** todos · **Ejecuta:** subagente OpenCode (en serie, nadie más trabaja a la vez) · **Revisa:** orquestador · **Rama:** `task/001-contratos`, que sale de `fase-1`
- **Depende de:** 000

## Objetivo

Dejar en `fase-1` todo lo que comparten las tareas de las olas 1 a 3, para que puedan trabajar en paralelo sin pisarse:
- entidades del dominio de la fase 1;
- `AsociaDbContext` con su configuración y la migración `Initial`;
- interfaces entre módulos;
- roles y políticas de autorización;
- menú enchufable;
- infraestructura de tests.

**Aquí no hay lógica de negocio ni páginas.** Las interfaces se definen, pero no se implementan. Las únicas excepciones son las implementaciones mínimas («stub») que se indican más abajo.

Este documento es la especificación. Si al implementarla algo no encaja (un tipo que no se puede mapear, un nombre que choca), **pregunta al orquestador con `ask` de Orca** antes de cambiarlo.

## Convenciones (recordatorio de la sección 5 del `AGENTS.md`)

- **Dinero:** `decimal` en el dominio. Un conversor global en `ConfigureConventions` lo guarda en la base de datos como céntimos en una columna `INTEGER`, con redondeo bancario a 2 decimales.
- **Fechas:** `DateOnly` para las fechas sin hora. Los instantes son `DateTime` en UTC con sufijo `Utc`.
- **Identificadores:** `int` autoincremental en todas las entidades.
- **Textos que escribe el usuario** (nombres de cuota, conceptos…): se guardan tal cual y no se traducen.
- **Enums:** se guardan como texto (`HasConversion<string>()`), para que la base de datos se entienda al leerla y añadir valores no rompa nada.

## Entidades (`src/Asocia.Core/<Modulo>/`)

### Settings
**`AssociationSettings`** (una sola fila, `Id = 1`)
| Campo | Tipo | Notas |
|---|---|---|
| `Name` | string (200) | obligatorio |
| `ShortName` | string? (50) | para la cabecera |
| `TaxId` | string? (20) | NIF de la asociación |
| `ContactEmail` | string? (200) | email público de contacto |
| `LogoFileName` | string? (200) | fichero dentro de `<DataPath>/uploads/` |
| `DefaultCulture` | string (5) | `es` o `ca` |
| `TimeZoneId` | string (64) | por defecto `Europe/Madrid` |
| `UpdatedAtUtc` | DateTime | |

### Members
**`Member`**
| Campo | Tipo | Notas |
|---|---|---|
| `MemberNumber` | int | único. Cada asociación trae su numeración, así que se puede editar |
| `FirstName` | string (100) | obligatorio |
| `LastName` | string (150) | obligatorio. Apellidos en un solo campo |
| `Email` | string? (254) | único cuando no es nulo. Se guarda en minúsculas y sin espacios. Sin email no hay login |
| `Phone` | string? (30) | |
| `NationalId` | string? (20) | DNI/NIE. Opcional (RGPD: se pide solo si la asociación lo necesita) |
| `BirthDate` | DateOnly? | para saber si es menor (no vota ni puede ser elegido) |
| `Address` | string? (300) | |
| `PreferredCulture` | string? (5) | idioma de sus emails. Si es nulo, se usa el de la asociación |
| `JoinedOn` | DateOnly | fecha de alta |
| `LeftOn` | DateOnly? | fecha de baja. Si es nulo, está activo |
| `LeaveReason` | `LeaveReason?` | `Voluntary`, `UnpaidFees`, `StatuteBreach`, `Deceased`, `Other` |
| `Notes` | string? (2000) | notas internas de la Junta |
| `SecurityStamp` | string (36) | cambia con cada baja o cambio de roles e invalida las sesiones abiertas |
| `CreatedAtUtc`, `UpdatedAtUtc` | DateTime | |

Métodos de dominio: `bool IsActive`, `bool IsMinorOn(DateOnly date)` y `string FullName`.

**`MemberRole`** (clave compuesta `MemberId` + `Role`): `Role` es `AppRole`, que vale `Treasurer`, `Secretary`, `President` o `Admin`. Ser socio activo con email ya implica el rol «socio» y no se guarda.

**`MemberPayerAlias`**: `Id`, `MemberId` y `Text` (string 200, normalizado). Son otros nombres con los que llegan los pagos de ese socio (su pareja, una empresa…). Se aprenden al confirmar emparejamientos.

**`MemberHistoryEntry`**: `Id`, `MemberId`, `OccurredAtUtc`, `Kind` (`Joined`, `DataChanged`, `Left`, `Rejoined`, `RolesChanged`), `Details` (string? 1000, en lenguaje neutro: qué campos han cambiado, no los valores) y `ByMemberId` (int?).

### Auth
**`MagicLinkToken`**: `Id`, `MemberId`, `TokenHash` (string 64, hex SHA-256, único), `CreatedAtUtc`, `ExpiresAtUtc` y `UsedAtUtc` (DateTime?). **Nunca se guarda el token en claro.**

### Email
**`OutboxMessage`**
| Campo | Tipo | Notas |
|---|---|---|
| `ToAddress` | string (254) | |
| `ToName` | string? (200) | |
| `Subject` | string (300) | |
| `HtmlBody` | string | |
| `TextBody` | string | |
| `Priority` | `EmailPriority` | `High` (enlaces mágicos), `Normal` o `Bulk` |
| `Status` | `OutboxStatus` | `Pending`, `Sent` o `Failed` |
| `Attempts` | int | |
| `NotBeforeUtc` | DateTime | para los reintentos con espera |
| `CreatedAtUtc`, `SentAtUtc?` | DateTime | |
| `LastError` | string? (2000) | |
| `Category` | string (50) | por ejemplo `magic-link` o `notice`, para informes |

Índice sobre (`Status`, `Priority`, `NotBeforeUtc`).

### Fees
**`FeeType`**: `Id`, `Name` (200), `Kind` (`Entry`, `Periodic` o `Extraordinary`), `Period` (`None`, `Annual`, `Semiannual`, `Quarterly` o `Monthly`; `None` si no es periódica), `DefaultAmount` (decimal), `IsActive` (bool) y `Description` (string? 1000).

**`FeeCharge`** (una deuda concreta de un socio)
| Campo | Tipo | Notas |
|---|---|---|
| `MemberId`, `FeeTypeId` | int | |
| `Concept` | string (200) | por ejemplo «Cuota anual 2027». Lo escribe la Junta |
| `PeriodStart` | DateOnly? | null en cuotas de ingreso y extraordinarias sin periodo |
| `PeriodEnd` | DateOnly? | |
| `Amount` | decimal | |
| `DueDate` | DateOnly | |
| `CancelledAtUtc` | DateTime? | deuda anulada o condonada |
| `CancelReason` | string? (500) | |
| `CreatedAtUtc` | DateTime | |

Índice único (`MemberId`, `FeeTypeId`, `PeriodStart`), para no generar dos veces la misma cuota periódica. Las cuotas extraordinarias pueden repetirse con `PeriodStart` nulo, así que el índice es único **solo cuando `PeriodStart` no es nulo** (`HasFilter`).

**`FeePayment`** (lo que se ha pagado de una deuda; una deuda puede tener varios pagos parciales)
| Campo | Tipo | Notas |
|---|---|---|
| `FeeChargeId` | int | |
| `Amount` | decimal | > 0 |
| `PaidOn` | DateOnly | |
| `Method` | `PaymentMethod` | `BankTransfer`, `Cash`, `Card` u `Other` |
| `BankTransactionId` | int? | si viene de un movimiento importado |
| `RecordedByMemberId` | int? | |
| `RecordedAtUtc` | DateTime | |
| `Notes` | string? (500) | |

En Core, en `Fees/FeeChargeStatus.cs`, va un enum `FeeChargeStatus` (`Pending`, `PartiallyPaid`, `Paid` o `Cancelled`) y una función pura `FeeChargeStatusCalculator.Compute(FeeCharge charge, IEnumerable<FeePayment> payments, DateOnly today)`, que devuelve el estado, lo pendiente y si está vencida. **Esta función sí se implementa en esta tarea**, con tests, porque la usan las tareas 021 y 032.

### Banking
**`BankAccount`**: `Id`, `DisplayName` (100), `Iban` (34, normalizado sin espacios y en mayúsculas, único), `ParserKey` (30, por ejemplo `caixabank`) y `CreatedAtUtc`.

**`BankStatementImport`**: `Id`, `BankAccountId`, `OriginalFileName` (255), `FileSha256` (64), `ImportedAtUtc`, `ImportedByMemberId` (int?), `TotalRows`, `NewRows`, `DuplicateRows`, y `FirstBookingDate`/`LastBookingDate` (DateOnly?). El fichero original **no se guarda**.

**`BankTransaction`**
| Campo | Tipo | Notas |
|---|---|---|
| `BankAccountId` | int | |
| `ImportId` | int | la importación que lo creó |
| `BookingDate` | DateOnly | columna `Data` |
| `ValueDate` | DateOnly | columna `Data valor` |
| `Movement` | string (500) | columna `Moviment` |
| `Details` | string (1000) | columna `Més dades` |
| `Amount` | decimal | positivo si es ingreso, negativo si es gasto |
| `Balance` | decimal? | columna `Saldo` |
| `Fingerprint` | string (64) | único por (`BankAccountId`, `Fingerprint`) |
| `Status` | `BankTransactionStatus` | `Unreviewed`, `Matched`, `NotAFee` o `Ignored` |
| `ReviewedByMemberId` | int? | |
| `ReviewedAtUtc` | DateTime? | |

El cálculo de `Fingerprint` lo implementa la tarea 031. En la fase 2 se añadirá la categoría con una migración nueva.

## Interfaces entre módulos

```csharp
// Core/Settings
public interface IAssociationSettingsProvider
{
    Task<AssociationSettings> GetAsync(CancellationToken ct = default); // nunca null
    void Invalidate();                                                  // tras guardar cambios
}
```
- **Stub en esta tarea:** devuelve unos valores por defecto construidos desde la configuración (`Asocia:DefaultCulture`, nombre «Asocia»). La tarea 010 lo sustituye por la versión real.
- El `RequestCultureProvider` de la tarea 000 tiene que pasar a usar esta interfaz para saber la cultura por defecto.

```csharp
// Core/Email
public sealed record EmailMessage(string ToAddress, string? ToName, string Subject, string HtmlBody, string TextBody, string Category);
public interface IEmailQueue     { Task EnqueueAsync(EmailMessage message, EmailPriority priority, CancellationToken ct = default); }
public interface IEmailTransport { Task SendAsync(EmailMessage message, CancellationToken ct = default); }   // SMTP real o fake de tests
```
- **Stub en esta tarea:** un `IEmailQueue` que solo escribe una línea en el log. La tarea 011 hace la cola real y el transporte SMTP.

```csharp
// Core/Banking
public interface IBankStatementParser
{
    string Key { get; }                                    // "caixabank"
    string DisplayName { get; }                            // "CaixaBank (.xls)"
    bool CanParse(string fileName, Stream content);        // debe dejar el stream en la posición 0
    ParsedStatement Parse(Stream content);                 // lanza BankStatementFormatException
}
public sealed record ParsedStatement(string? AccountIban, IReadOnlyList<ParsedTransaction> Transactions);
public sealed record ParsedTransaction(int RowNumber, DateOnly BookingDate, DateOnly ValueDate,
                                       string Movement, string Details, decimal Amount, decimal? Balance);
public sealed class BankStatementFormatException(string message, int? rowNumber = null) : Exception(message)
{ public int? RowNumber { get; } = rowNumber; }
```
- Los parsers se registran como `IEnumerable<IBankStatementParser>`, y el importador elige el primero cuyo `CanParse` devuelva `true`.
- `Transactions` va en el orden del fichero.

```csharp
// Web: quién es el usuario actual
public interface ICurrentMember
{
    int? MemberId { get; }
    bool IsAuthenticated { get; }
    bool IsInRole(AppRole role);
}
```
Se implementa leyendo los claims `NameIdentifier` (el `MemberId`) y `Role`. Esta implementación es real, no un stub.

## Autorización (`src/Asocia.Web/Auth/Policies.cs`)

| Política | Quién la cumple |
|---|---|
| `Policies.Member` | cualquier usuario autenticado |
| `Policies.Treasury` | `Treasurer`, `President` o `Admin` |
| `Policies.Secretary` | `Secretary`, `President` o `Admin` |
| `Policies.Board` | `Treasurer`, `Secretary`, `President` o `Admin` |
| `Policies.Admin` | `Admin` |

- Las políticas se registran en esta tarea.
- El esquema de cookies (`Asocia.Auth`, sesión deslizante de `Auth:SessionDays` días, 30 por defecto, `HttpOnly`, `Secure`, `SameSite=Lax`) también se registra aquí, con `LoginPath = /Auth/Login`. La página de login la hace la tarea 013.
- Todas las páginas exigen `Policies.Member` por defecto (`AuthorizeFolder("/")`), salvo `/Index`, `/Auth/*`, `/Error` y el cambio de idioma.

## Menú enchufable

Para que ningún módulo tenga que editar `_Layout.cshtml`:

```csharp
public sealed record NavigationItem(string Url, Type ResourceType, string TextKey, string? Policy, int Order);
```
Cada módulo registra sus entradas con `services.AddSingleton(new NavigationItem(...))` dentro de su propio `AddXxx()`. El layout las muestra en el orden de `Order` y solo enseña las que el usuario puede ver según su política (`IAuthorizationService`).

## `AsociaDbContext`

- Un `DbSet` por entidad.
- Configuración con `IEntityTypeConfiguration<T>`, una clase por entidad, en `Infrastructure/Persistence/Configurations/<Modulo>/`.
- Restricciones `ON DELETE`: `Restrict` en todo. Las bajas de socios son bajas lógicas (`LeftOn`); nunca se borra un socio con historial.
- Seed: ninguno. La fila de `AssociationSettings` la crea la tarea 010 si no existe.
- **Migración `Initial`** con todo lo anterior, en `Infrastructure/Persistence/Migrations/`.

## Infraestructura de tests

**`tests/Asocia.Tests/Infrastructure/`**
- `AsociaWebApplicationFactory`:
  - usa un `DataPath` temporal por instancia, que se borra al final;
  - registra un `FakeTimeProvider` propio (no hay paquete aprobado para esto, así que se escribe a mano) y un `FakeEmailTransport` que guarda los emails en memoria;
  - registra un esquema de autenticación de test: la cabecera `X-Test-Member: <id>` autentica como ese socio con sus roles leídos de la base de datos. **Solo existe en el proyecto de tests**, nunca en la app.
- `TestData`: constructores de datos inventados (`TestData.Member(...)`, `TestData.FeeType(...)`), con nombres y emails ficticios (`@example.org`).
- Test que comprueba que la migración `Initial` se aplica en una base de datos vacía y que el modelo no tiene cambios pendientes (`HasPendingModelChanges() == false`).

**`tests/Asocia.E2E/Infrastructure/`**
- Fixture con Kestrel (como en la tarea 000) y el mismo esquema de autenticación de test.
- Helper `LoginAsAsync(IPage page, int memberId)` que pone la cabecera con `page.SetExtraHTTPHeadersAsync`.

## Ficheros que puede tocar
- `src/**`
- `tests/**`

## Ficheros que no puede tocar
`AGENTS.md`, `docs/`, `.github/`, `LICENSE`, `Dockerfile`, `compose.yml` y `Caddyfile`.

## Criterios de aceptación
1. `dotnet build` sin avisos y `dotnet test` en verde.
2. La migración `Initial` existe, se aplica en una base de datos vacía y `HasPendingModelChanges()` es `false`. *(integración)*
3. Un `decimal` de 12,34 € se guarda como `1234` en la columna `INTEGER` y se lee como `12.34m`. *(integración)*
4. Si se insertan dos socios con el mismo email (aunque cambien mayúsculas o espacios) o con el mismo número de socio, falla. *(integración)*
5. `FeeChargeStatusCalculator` funciona en todos los casos: sin pagos, pago parcial, pago completo, pago de más, deuda anulada y deuda vencida. *(unitarios)*
6. Una página de prueba registrada solo en los tests, con `Policies.Treasury`, devuelve 403 a un socio sin roles y 200 a un tesorero. *(integración)*
7. Un `NavigationItem` registrado en los tests con política `Admin` solo aparece en el menú si el usuario es admin. *(integración)*
8. La portada y el cambio de idioma de la tarea 000 siguen funcionando. *(Playwright)*

## Tests que tienen que pasar
- `Asocia.Tests`: `Persistence/InitialMigrationTests`, `Persistence/MoneyConversionTests`, `Persistence/UniqueConstraintTests`, `Fees/FeeChargeStatusCalculatorTests`, `Auth/PolicyTests` y `Shared/NavigationTests`.
- `Asocia.E2E`: todos los de la tarea 000.

## Al terminar
Lista de comprobación del `docs/tasks/README.md`. En el resumen, enumera cualquier cosa de esta especificación que hayas tenido que adaptar y por qué.
