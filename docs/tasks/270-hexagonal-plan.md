# 270–276 · Plan: arquitectura hexagonal completa

Lo decidió el usuario el 2026-12-18. Antes de este plan van los retoques 262, 263 y 264.

## Punto de partida
- `Core` no depende de nada. `Infrastructure` depende de `Core`. `Web` depende de los dos.
- Los adaptadores externos (bancos, SMTP, IMAP y reloj) ya van detrás de puertos de `Core`.
- **El problema:** los casos de uso (unos 35 servicios, unas 14.000 líneas) están en `Infrastructure` y usan `AsociaDbContext` directamente. Por eso las reglas no se pueden probar sin SQLite y el núcleo depende de EF Core.

## Arquitectura objetivo
```
Web (adaptador de entrada: Minimal APIs, cookie, textos .resx)
  │  llama a los puertos de entrada (I<Algo>Service, que ya existen en Core)
  ▼
Core/<Módulo>
  ├─ entidades con comportamiento (member.Leave(...), charge.Cancel(...), charge.RecordPayment(...))
  ├─ <Módulo>Rules: reglas puras (tareas 263 y 264)
  ├─ casos de uso: implementaciones de I<Algo>Service, que solo conocen puertos
  └─ puertos de salida: I<Agregado>Repository, IUnitOfWork, IEmailQueue, TimeProvider…
  ▲
Infrastructure/<Módulo> (adaptadores de salida)
  ├─ Ef<Agregado>Repository y EfUnitOfWork, sobre AsociaDbContext
  └─ consultas de lectura (I<Algo>QueryService) con EF, sin pasar por repositorios
```

## Decisiones del plan
1. **Las lecturas se quedan en `Infrastructure`** (CQRS ligero). Los `I…QueryService` son puertos de `Core` implementados con EF, con proyecciones a records. Pasarlas por repositorios sería más lento y no aporta nada. Solo se mueven a `Core` los **comandos**: lo que cambia estados o reparte dinero.
2. **Un repositorio por agregado**, nunca genérico: `IMemberRepository`, `IFeeChargeRepository`, `ICashMovementRepository`… Sus métodos tienen nombres del dominio: `FindActiveByEmailAsync`, `HasPaymentsAsync`…
3. **`IUnitOfWork`** en `Core/Common`, con `SaveChangesAsync` y `BeginTransactionAsync` (devuelve un `IUnitOfWorkTransaction`). Lo implementa `EfUnitOfWork`. Las 20 transacciones explícitas actuales pasan a usarlo.
4. **Las entidades siguen siendo las del mapeo de EF.** No se crean modelos de persistencia aparte: sería duplicar todo el modelo. Las configuraciones de EF siguen en `Persistence/`, fuera de `Core`. A las entidades se les añaden métodos que protegen sus invariantes, y los setters se van cerrando poco a poco cuando no rompa EF.
5. **No cambia el comportamiento.** Los endpoints, los DTO, el OpenAPI, los códigos de error y la base de datos siguen igual. **No se esperan migraciones.** Si una tarea necesita una, para y avisa.
6. **Tests:**
   - los tests de integración que ya existen siguen pasando sin cambios: son la red de seguridad;
   - cada caso de uso movido tiene tests unitarios con repositorios falsos en memoria, en `tests/Asocia.Tests/<Módulo>/UseCases/`;
   - un test de arquitectura, hecho con reflexión y **sin dependencias nuevas**, comprueba que ningún tipo de `Core` usa `Microsoft.EntityFrameworkCore` y que `Web` no usa `AsociaDbContext` fuera de `Modules/`.

## Ajustes tras la tarea 271 (2026-12-18)
- **`IUnitOfWork`** vale tal cual. Todos los adaptadores comparten el `AsociaDbContext` del scope, y así una consulta de otro módulo cae dentro de la misma transacción: por ejemplo, `IsLastActiveAdminAsync` dentro de la baja. Esa garantía no se puede romper.
- **Puertos de entrada que mezclan lecturas y comandos:** no se dividen. El caso de uso de Core reenvía las lecturas a su `I…QueryService`, igual que en Settings. Así ninguna tarea tiene que tocar módulos ajenos.
- **«Hoy» de la asociación:** la tarea 272 crea un puerto `IAssociationClock` en `Core/Settings` con `TodayAsync(ct)`, implementado con `AssociationClock`, y lo usan los casos de uso de 272 a 276. Siempre se pide **antes** de `BeginTransactionAsync`.
- **Historial de socios:** la tarea 272 mueve `AddHistoryEntry`, y probablemente también `FindActiveMemberWithRolesAsync`, de `IMemberRoleRepository` a `IMemberRepository`, y ajusta `RoleAssignmentService` en consecuencia.
- **Ficheros:** cuando un caso de uso toca el disco, lo hace detrás de un puerto de almacenamiento, como `IAssociationLogoStorage`.
- **Pendiente de la 272:** `SystemAccountManagementService` (Settings), que solo adapta `SystemAccountService`.

## Ajustes tras la tarea 272 (2026-12-19, decididos por el orquestador)
- **`IUnitOfWork.BeginTransactionAsync` admite anidamiento.** Si ya hay una transacción abierta en el scope, devuelve una transacción «de paso»: su `CommitAsync` y su `DisposeAsync` no hacen nada, y manda la transacción de fuera. Esto sustituye a `db.Database.CurrentTransaction`, que hoy usa `FeeChargeService.TransactAsync`. Se añade además `bool HasActiveTransaction`. Lo hace la tarea 273.
- **Unicidad:** `EfUnitOfWork.SaveChangesAsync` traduce la violación de una restricción única de SQLite a `UniqueConstraintException`, una excepción nueva en `Core/Common`. Cuando exista, se retira `IMemberRepository.TrySaveChangesAsync`. Lo hace la tarea 273, y tiene que ajustar el registro de socios sin cambiar su comportamiento.
- **`IMemberFeeMaintenance`** (creado en la 272) se sustituye en la 273 por `IFeeChargeRepository` y reglas puras en `FeeRules`, y su registro pasa a `FeesModule`. `FeeClock` se sustituye por `IAssociationClock`.
- **Fachadas temporales:** `SystemAccountService` (estática) y `MemberAnonymizer` (constantes) se retiran en la 276.

## Ajustes tras la tarea 273 (2026-12-19)
- `IUnitOfWork.BeginTransactionAsync` ya admite anidamiento, y existe `UniqueConstraintException`. Los servicios que hoy miran `CurrentTransaction` (`CashBookService`, `CategorizationService` y `PaymentReconciliationService`) pasan a usar `IUnitOfWork`.
- Al borrar un pago de caja desde Ledger, se usa un método propio de la entidad (`FeeCharge.RemoveCashPayment`), `IFeeChargeRepository.RemovePayment` e `IReceiptService.SyncAfterPaymentRemovedAsync`. `RemovePayment` rechaza los pagos de caja a propósito.
- `catch (DbUpdateException)`: solo se traduce a `UniqueConstraintException` cuando de verdad es por un valor repetido. Las claves foráneas rotas al borrar se tratan aparte, con una comprobación previa o con un puerto, sin cambiar la respuesta.
- `CashBookQueryService` usa `IAssociationClock`.
- Los fakes de Fees (`FeesFakes.cs` y `FeesWorld`) se reutilizan en los tests de Ledger y Banking.

## Ajustes tras la tarea 274 (2026-12-19)
- `ILedgerBankTransactionRepository` (Ledger) y el futuro `IBankTransactionRepository` (Banking) los puede implementar el mismo adaptador EF. Los métodos de Ledger se pueden pasar a Banking, sin cambiar a quien los usa.
- Para deshacer una conciliación hace falta `FeeCharge.RemoveBankPayment`, análogo a `RemoveCashPayment`, seguido de `IReceiptService.SyncAfterPaymentRemovedAsync`.
- Se reutilizan las reglas de `LedgerRules` (`SuggestCategory`, `IsClassifiable`, `KindOfAmount`, `Accepts`, `BankConcept`) y los fakes `LedgerWorld`/`FeesWorld`.
- Si un caso de uso necesita cargar varias deudas, se añade `IFeeChargeRepository.ListByIdsAsync`, para no hacer N consultas. Es crítico en la conciliación, por `ReconcilePerformanceTests`.

## Ajustes tras la tarea 275 (2026-12-19): lista de cierre para la 276
- Unificar `ILedgerBankTransactionRepository` e `IBankMovementRepository` en un único adaptador EF. Si encaja, `IPayerAliasRepository` pasa a `IMemberRepository`.
- Unificar la lectura de cuentas repetida (`ReconciliationReviewQueryService.LoadAccountsAsync`, `BankMovementService` y `BankAccountQueryService`).
- `HomeSummaryService` usa `IBankStatementImportQueryService` directamente.
- Corregir `FakeMemberRepository.Copy`, que no copia `RecurringFeeTypeId` ni `RecurringFeeAmount`.
- Retirar las fachadas temporales `SystemAccountService` (estática), `MemberAnonymizer` (constantes) y `BalanceChecker`. Se pueden ajustar los tests que las nombran, sin cambiar sus aserciones.
- Test de arquitectura estricto: mirar también los subespacios (`Core/<Módulo>/*`) y quitar las excepciones que ya no hagan falta.
- Revisar el test intermitente `Api.Fees.FeeChargesEnsureDueApiTests`, que falla a veces con la máquina cargada; posible carrera con `RecurringFeeHostedService`.

## Orden (en serie: las tareas comparten `IUnitOfWork` y hay llamadas entre módulos)
| Tarea | Contenido | Depende de |
|---|---|---|
| [271](271-hexagonal-base-y-ajustes.md) | Contratos comunes (`IUnitOfWork`), `EfUnitOfWork`, test de arquitectura y piloto con **Settings** (y `RoleAssignmentService`) | 262, 263, 264 |
| [272](272-hexagonal-socios.md) | **Members**: registro, alta, anonimización, capital y cuentas técnicas | 271 |
| [273](273-hexagonal-cuotas.md) | **Fees**: cuotas, tipos, recibos y cuotas mensuales | 272 |
| [274](274-hexagonal-caja.md) | **Ledger**: caja, cuentas, categorías, clasificación, justificantes, buzón y exportación | 273 |
| [275](275-hexagonal-banco.md) | **Banking**: importación y conciliación | 273, 274 |
| [276](276-hexagonal-resto-y-cierre.md) | **Auth, Email, Audit y Home**, test de arquitectura estricto, documentación y AGENTS.md | 275 |
| [277](277-tests-unitarios-sin-sqlite.md) | **Tests**: unitarios sin SQLite donde baste; SQLite solo para adaptadores, API, concurrencia y algún punta a punta; se borran los repetidos | 276 |

Cada tarea es un PR revisable por sí solo y deja la aplicación funcionando. Si una tarea sale demasiado grande, el subagente la divide en commits por servicio, y en ningún caso deja un módulo a medias entre dos tareas.
