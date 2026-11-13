# 003 · Ajustes de los contratos (revisión de la 000 y la 001)

- **Fase:** 1 · **Módulo:** Persistence y tests/Support · **Ejecuta:** subagente OpenCode · **Revisa:** orquestador · **Rama:** `task/003-ajustes-contratos`, que sale de `fase-1`
- **Depende de:** 001
- **Origen:** revisión independiente (Codex) de las tareas 000 y 001.
- **Migración:** **sí**, una nueva (`AddMissingForeignKeys`). Es la única tarea que crea una migración mientras está en marcha.

## Objetivo

Corregir tres puntos de los contratos compartidos antes de la ola 2, sin romper las tareas de la ola 1, que se están haciendo en paralelo.

## Alcance

### 1. Claves foráneas que faltan (migración nueva)
Algunas columnas guardan el `Id` de otra entidad sin relación ni clave foránea:

| Columna | Debe apuntar a |
|---|---|
| `FeePayment.BankTransactionId` | `BankTransaction` |
| `FeePayment.RecordedByMemberId` | `Member` |
| `BankStatementImport.ImportedByMemberId` | `Member` |
| `BankTransaction.ReviewedByMemberId` | `Member` |
| `BankTransaction.ImportId` | `BankStatementImport` (comprueba si ya la tiene) |
| `MemberHistoryEntry.ByMemberId` | `Member` (además de su `MemberId`) |

- Configura cada una con `HasOne<T>().WithMany().HasForeignKey(...)`, todas con `Restrict`, **sin añadir propiedades de navegación a las entidades de Core**.
- **No edites la migración `Initial`.** Crea una nueva, `AddMissingForeignKeys`. SQLite reconstruye la tabla para añadir claves foráneas; EF lo hace solo. Revisa el SQL generado.

### 2. Validación de las fechas `Local` en todas las formas de guardar
`AsociaDbContext` solo valida en `SaveChanges()` y `SaveChangesAsync(CancellationToken)`. Hay que validar en las sobrecargas con `acceptAllChangesOnSuccess`, `SaveChanges(bool)` y `SaveChangesAsync(bool, CancellationToken)`, que son las que llaman todas las demás.

### 3. Modo de autenticación real en las factorías de test
Ahora las factorías siempre usan el esquema `Test`, que autentica con la cabecera `X-Test-Member`. La tarea 013 (login con enlace mágico) necesita probar la cookie real.
- En `tests/Asocia.Tests/Support/AsociaWebFactory.cs` y `tests/Asocia.E2E/Support/KestrelFactory.cs`, añade una opción, por ejemplo `UseRealAuthentication = true` o un constructor/subclase, que **no** registre el esquema `Test` y deje la cookie real de `PlatformModule`. **Por defecto todo sigue como ahora**, para que no se rompa ningún test.
- `KestrelFactory` también tiene que exponer un `FakeEmailTransport` y un `FakeTimeProvider` registrados en la app, como `AsociaWebFactory`, para que un test de Playwright pueda leer el email enviado y avanzar el reloj. Si `IEmailTransport` todavía no tiene ninguna implementación registrada (llega con la tarea 011), regístralo igualmente en la factoría. La factoría manda en los tests.
- La cookie es `Secure`. Comprueba que Chromium la acepta en `http://127.0.0.1` o `http://localhost` (a localhost lo trata como contexto seguro). Si no la acepta, pregunta antes de cambiar la política de la cookie.
- Un test que lo demuestre: con la autenticación real, una página con `Policies.Member` redirige a `/Auth/Login`. Basta con comprobar la redirección; la página de login todavía no existe.

## Ficheros que puede tocar
- `src/Asocia.Infrastructure/Persistence/AsociaDbContext.cs`
- `src/Asocia.Infrastructure/Persistence/Configurations/**`
- `src/Asocia.Infrastructure/Persistence/Migrations/**` (**solo** para añadir la migración nueva)
- `tests/Asocia.Tests/Support/AsociaWebFactory.cs`
- `tests/Asocia.E2E/Support/KestrelFactory.cs`
- `tests/Asocia.Tests/Persistence/**`
- `tests/Asocia.Tests/Auth/**`

## Ficheros que no puede tocar
Todo lo demás. En concreto, las entidades de `src/Asocia.Core`, `PlatformModule.cs` y los demás ficheros de `Support/`.

## Criterios de aceptación
1. Guardar un `FeePayment` con un `BankTransactionId` que no existe falla con `DbUpdateException`. Borrar un `BankTransaction` con pagos falla. *(integración)*
2. `HasPendingModelChanges()` sigue en `false` y una base de datos vacía migra hasta `AddMissingForeignKeys`. *(integración)*
3. Una base de datos creada solo con `Initial` y con datos (un socio, un pago…) migra a la nueva versión sin perder nada. *(integración)*
4. `SaveChanges(false)` y `SaveChangesAsync(false, ct)` también rechazan las fechas `Local`. *(integración)*
5. Con la autenticación real, una página con `Policies.Member` redirige a `/Auth/Login`. Con el modo por defecto, la cabecera `X-Test-Member` sigue funcionando. *(integración)*
6. Todos los tests que ya existían siguen en verde.

## Al terminar
Lista de comprobación del `docs/tasks/README.md`. En el resumen, incluye el SQL generado por la migración nueva.
