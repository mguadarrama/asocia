# Zona: Tesorería

Cuotas (Fees), banco (Banking), contabilidad y caja (Ledger), e informes. Primero lee [README.md](README.md).

## Decisiones del usuario (no cambiar sin preguntar)
- **No hay concepto de «deuda» en la interfaz.** Las cuotas mensuales son **meses**: «2026-10, pendiente o pagado». Lo que debe un socio son los meses pendientes desde su fecha de alta.
- **Los movimientos del banco no se pueden borrar desde la web**, ni una línea. Sí se puede **deshacer** una asignación o una clasificación entera.
- **El mes lo decide el tesorero.** La app propone uno y el tesorero lo cambia en el desplegable: el mes de referencia y los 6 anteriores, más los pendientes más antiguos. Nunca se ofrecen meses futuros, salvo el sugerido cuando todo está pagado.
- **Cada socio puede tener su propio importe** (Member.RecurringFeeAmount): unos pagan 150 € y otros 151 o 152 €, para identificar el pago. Si está vacío, se usa el importe del tipo de cuota.
- **Pago de atrasos (tarea 050):** si el importe cubre más de un mes y hay meses pendientes anteriores al de referencia, se propone el **pendiente más antiguo**. Con una sola cuota, se propone el mes de referencia.
- **Cotitular:** es solo un dato de la ficha. No se usa para emparejar pagos: esos se asignan a mano.
- Los nombres de pagador (MemberPayerAlias) **se aprenden solos** al confirmar una asignación y se olvidan al deshacerla si ya no se usan. No hay pantalla para gestionarlos.
- No hay puntuación mínima en Revisar ingresos: se quitó a propósito.

## Cuotas mensuales
- `Core/Fees/RecurringFeePlanner.cs` es **puro**: Suggest (mes propuesto), PlanPayments (reparto de un importe: primero el mes elegido y después los pendientes por orden cronológico) y Options (el desplegable). Toda regla nueva de meses va aquí, con tests puros.
  - Si el mes de referencia todavía no tiene fila, `Suggest` lo trata como una cuota virtual con pendiente `currentAmount`: un pago de un solo mes va ahí y no a un atraso anterior; si el importe da para más de un mes, sigue mandando el pendiente más antiguo (tarea 050).
- `RecurringFeeCalendar` (dentro de `Core/Fees/IRecurringFeeService.cs`): TargetMonth tiene en cuenta FeeType.EarlyPaymentDays. Un pago hecho pocos días antes de fin de mes cuenta para el mes siguiente.
- `Infrastructure/Fees/RecurringFeeService.cs`:
  - **EnsureChargesAsync** crea los meses que faltan, desde el mes de alta hasta el **mes siguiente** al actual, sin pasar del mes de baja.
  - Se llama al arrancar y cada 24 h (RecurringFeeHostedService), al abrir Revisar ingresos y «Quién debe qué» **solo a través de `POST /api/v1/fee-charges/ensure-due`** (lo llama React; los GET ya no escriben), al dar de alta o editar un socio, y al «Asignar a los socios activos sin cuota».
  - Es idempotente: cada cuota generada lleva `FeeCharge.IsRecurring = true` y hay un índice único filtrado (MemberId, PeriodStart) para las no anuladas. Un socio solo puede tener **una cuota mensual por mes, sea cual sea el tipo**: cambiar de tipo no duplica enero y los meses ya creados no se tocan; el tipo nuevo se usa a partir del primer mes sin cuota.
  - **EnsureMonthChargeAsync** (banco, caja y sugerencias) rechaza con `FeeChargeOutsideMembershipException` los meses anteriores al alta o posteriores a la baja; el mes de la baja sí vale. Las páginas traducen el error.
  - La suspensión de un socio (baja) **anula en la misma transacción** los meses posteriores a la fecha de baja que no tengan pagos. Los que tienen pagos se quedan. `CancelReason = FeeCancelReasons.AfterLeave` distingue esta anulación automática de una hecha a mano.
  - **Reingreso o corrección de la baja**: los meses que vuelven a estar dentro del periodo de alta y que anuló la baja se rehabilitan solos (EnsureCharges y los dos flujos de socio). Una cuota anulada a mano no vuelve.
- `FeeCharge.IsRecurring` separa estas cuotas de las periódicas generadas a mano (que pueden compartir mes con la mensual) y de las extraordinarias.
- FeeChargeStatus puede ser Pending, PartiallyPaid o Paid. Un mes puede tener varios pagos, de banco y de caja.
- **Importes**: la base de datos guarda céntimos. `MoneyRules.HasMoreThanTwoDecimals` rechaza en los servicios cualquier importe con más de 2 decimales (0,004 € no puede acabar guardado como 0,00 €); las páginas de cuotas ya lo validaban y la caja ahora también.
- **Fechas de negocio**: «hoy» se calcula con `AssociationSettings.TimeZoneId` (helper `LocalTime` en las páginas), no con la fecha UTC. Afecta a la generación diaria, Revisar ingresos, caja y cuotas. Los instantes de auditoría siguen en UTC.
- **Rendimiento:** EnsureChargesAsync recorre los socios uno a uno (N consultas). Revisar ingresos hace unas 500 consultas con muchos socios. ReconcilePerformanceTests mide eso: es una colección no paralela, con calentamiento y un límite de 5 s. No rompas esa prueba.
- FeeChargeStatus puede ser Pending, PartiallyPaid o Paid. Un mes puede tener varios pagos, de banco y de caja.

## Servicios de cuotas (tarea 211)
Las páginas de `Pages/Fees` no usan `AsociaDbContext`: piden todo a servicios.
- `IFeeChargeQueryService` (`Infrastructure/Fees/FeeChargeQueryService.cs`): lecturas. Lista de «Quién debe qué» (filtros por estado, tipo, año y socio, orden por vencimiento y los totales sin anuladas), exportación, ficha de una cuota con sus pagos, datos del formulario de cuota suelta, datos y vista previa del formulario de generación, cuotas de un socio y el movimiento bancario de un pago (para deshacer la conciliación). Devuelve records (`FeeChargeItem`, `FeeTypeOption`…), nunca entidades con seguimiento.
- `IFeeTypeService` (`Infrastructure/Fees/FeeTypeService.cs`): lista de tipos con el número de socios activos sin cuota, edición, alta, activar/desactivar, borrar (con cuotas da `TypeHasCharges`) y asignación masiva del tipo mensual (con `TypeNotMonthly` si el tipo no toca).
- `IFeeChargeService`: los comandos clásicos y sus sobrecargas con record (`FeeChargeCreateCommand`, `FeeChargeGenerateCommand`, `FeePaymentCommand`, `FeeChargeCancelCommand`). Las reglas de negocio lanzan `FeeValidationException` con `FeeRuleViolation` y un `FeeRuleCode`; la página traduce con `Pages/Fees/FeeValidationMessages.cs` a las claves de `FeesText` que ya existían (los `.resx` no cambian). Los importes siguen dando `ArgumentException` (regla de dinero compartida con caja y banco y fijada por tests).
- La firma clásica `CreateSingleAsync` deja crear una cuota con tipo periódico (otros módulos y tests la usan para sembrar datos); la regla «una cuota suelta no es periódica» la aplica el comando `CreateAsync(FeeChargeCreateCommand)`, que es el que usa el formulario.
- `FeeClock.TodayAsync` calcula «hoy» con la zona de `AssociationSettings`, igual que `LocalTime` en la web: las lecturas de cuotas no usan la fecha UTC.

## Banco
- El parser es `Infrastructure/Banking/Parsers/CaixaBankXlsParser.cs` y `CaixaBankRowParser.cs`, detrás de `IBankStatementParser`. El extracto viene **del más reciente al más antiguo**.
- **Caixa d'Enginyers** (tarea 258): `CaixaEnginyersHtmlParser`, con `Key = "caixa-enginyers"`. Su `.xls` es **HTML en windows-1252** (se lee con un lector propio de `<tr>`/`<td>`, sin dependencias) y viene **del más antiguo al más reciente**; el parser comprueba la cadena de saldos y falla con la fila si no cuadra. `Movement` es el texto antes de `:` (o la primera palabra) y `Details` el resto. Como el orden es el inverso de CaixaBank, `BalanceChecker` acepta las dos direcciones (deduce cuál por las fechas): si no, cada importación avisaría de saldos que no cuadran. La pantalla de importación no elige banco: `CanParse` decide.
- **Sin duplicados:** se usa TransactionFingerprint. `TransactionFingerprint.Normalize` (trim, espacios colapsados, mayúsculas y sin acentos) también sirve para las reglas de categoría. Al importar se puede indicar «desde» y «hasta».
- **Orden dentro del día:** el Id de un movimiento **no** indica su orden real. El saldo de cierre de un día se saca con `Core/Ledger/BalanceChain.cs`, que comprueba que el Balance de cada movimiento sea el anterior más su Amount. Úsalo siempre que necesites «el último saldo».
- **Emparejar:** `Infrastructure/Banking/Reconciliation/PaymentReconciliationService.cs` busca por el nombre del ordenante y el concepto (las columnas Movement y Details) y por el importe. Con cuota mensual usa TryMonthlyAllocationAsync, es decir, el planner. Pagar de más da FeeOverpaymentException, salvo que se permita.
- La página Revisar ingresos (`Pages/Banking/Reconcile.cshtml.cs`) solo recoge la entrada y prepara la vista: las consultas y las reglas están en `IReconciliationReviewService` (ver la lista de servicios más abajo).
- «Asignado a» (socio y mes, o categoría) es el mismo helper en todas partes: `Pages/Ledger/MovementAssignment.cs`. La cobertura («marzo y abril 2027») se compone en la página con los conceptos que devuelve el servicio.

## Servicios de Banking (tarea 212)
Las páginas de `Pages/Banking` ya no usan `AsociaDbContext`: interfaz en `Core/Banking`, implementación en `Infrastructure/Banking`. La API usará exactamente lo mismo.

- `IBankAccountService`: `ListAsync` (nombre e IBAN enmascarado), `GetAsync` (IBAN completo, solo la ficha) y `RenameAsync` (comando; error `BankAccountException` con `AccountNotFound`, `NameRequired` o `NameTooLong`).
- `IBankMovementService.ListAsync(BankMovementQuery)`: la tabla de movimientos con los filtros, el orden, la paginación y los totales de todo lo filtrado (no solo de la página). Devuelve `BankMovementRow` con los conceptos de los meses que cubre cada pago. Hace un número fijo de consultas: los tests de rendimiento cuentan las consultas y no deben crecer con las filas.
- `IBankStatementImporter`: además de importar, `ListImportsAsync` devuelve el historial ya proyectado (`BankStatementImportRow`); el nombre de quien importó se compone en memoria.
- `IReconciliationReviewService` (Revisar ingresos):
  - `LoadAsync`: **solo lectura**. La página de 25 calcula sugerencias y meses en memoria con `RecurringFeePlanner` sobre una foto por petición. Los meses que faltan no se crean: son cuotas virtuales. Un socio con cuota mensual y nada pendiente recibe un cargo virtual (`ChargeId = 0`, importe vigente) solo para que el emparejador lo proponga; el mes real lo decide `RecurringFeePlanner` con la fecha del movimiento y el cargo se crea al confirmar.
  - `SearchMembersAsync`: el buscador «Otro socio» con esa misma foto; devuelve también la página cargada para que el render sin JavaScript no repita consultas.
  - `ConfirmAsync`: resuelve los cargos (mes elegido o sugerido) y confirma el pago **en una sola transacción**, como hacía la página; los errores siguen siendo `ReconciliationException`, `FeeOverpaymentException` y `FeeChargeOutsideMembershipException`.
  - `GetDoneAsync`: estado final del movimiento (socio y conceptos) para el parcial de la fila.
- No-cuota, ignorar, deshacer y la confirmación masiva siguen en `IPaymentReconciliationService`; la página traduce los errores por su código y compone la confianza, el reintento por pago de más y el selector de socio.

## Contabilidad y caja
- LedgerCategory tiene un Kind: Expense, Income o **Transfer**. Una categoría Transfer vale para importes positivos y negativos, en el banco y en la caja.
- CategoryRule tiene MovementKey y DetailsKey, normalizadas. Las aplica `Infrastructure/Ledger/CategorizationService.cs`.
- Al **deshacer** un movimiento Categorized se quita también la categoría (AlreadyCategorized). Ya hubo un bug con esto.
- **Caja:** está en `Infrastructure/Ledger/CashBookService.cs`.
  - Los apuntes **sí** se pueden editar y borrar.
  - Un apunte con FeePaymentId es un cobro de cuota en efectivo: no se le puede cambiar el importe ni la fecha. Al borrarlo se borra también su pago, en una transacción, y el mes vuelve a quedar pendiente.
  - La descripción de un cobro de cuota es «Cuota <mes>» y **no copia el nombre ni el alias**: la vista de Caja y el Estado de cuentas sacan el socio del pago enlazado. Así, al anonimizar, el nombre desaparece solo. Al anonimizar también se reescriben las descripciones antiguas (las que sí lo llevaban) y se borran las notas de los pagos del socio.
- Un pago en efectivo **no** se puede quitar desde Cuotas: da CashPaymentRemovalException, con un texto traducido. Uno del banco da BankPaymentRemovalException. Ninguno de los dos puede acabar en un 500.
- **Estado de cuentas:** `Infrastructure/Ledger/AccountStatementReportService.cs` hace un número fijo de consultas.
  - Los traspasos (Transfer) quedan fuera de los ingresos y los gastos, pero cuentan para el saldo.
  - Se tiene que cumplir: saldo inicial + ingresos − gastos + traspasos = saldo final, en cada mes y en el total.
  - El grupo «Cuotas de socios» suma los ingresos Matched del banco y los cobros en efectivo.

## Servicios del libro de caja (tarea 213)
Las páginas de `Pages/Ledger` ya no usan `AsociaDbContext`. La única excepción es `MovementAssignment.LoadPaymentsAsync`, un helper de texto que comparten Banco e Inicio y que no es una página.
- `ILedgerCategoryService` (`Infrastructure/Ledger/LedgerCategoryService.cs`): categorías (lista por tipo/orden/nombre, ficha, siguiente orden, alta, edición y activar/desactivar). El tipo no se cambia al editar. Códigos `LedgerCategoryErrorCode`: `NotFound`, `NameRequired`, `NameTooLong`, `NameDuplicate`.
- `ICashAccountService` (`CashAccountService.cs`): cajas de efectivo (lista con saldo en una sola consulta de sumas, ficha, alta, edición y activar/desactivar). Códigos `CashAccountErrorCode`: `NotFound`, `NameRequired`, `NameTooLong`, `NameDuplicate`, `OpeningDateRequired`. Un saldo con más de 2 decimales sigue dando `ArgumentException`.
- `ICashBookQueryService` (`CashBookQueryService.cs`): lectura de Caja (cuentas, filtros efectivos, meses, filas con saldo acumulado y totales, apunte para editar con sus categorías activas) y el buscador de socios del cobro en efectivo, que devuelve los meses con `IRecurringFeeService`. «Hoy» sale de `FeeClock` (zona horaria de Ajustes), no de UTC.
- `ICashBookService`: las escrituras no cambian. Se añadieron sobrecargas con `CashEntryCreateCommand`, `CashEntryUpdateCommand` y `CashFeePaymentCommand` para la página y la futura API.
- `ICategorizationService`: además de clasificar, lee las reglas (`GetRulesAsync`) y cambia su categoría o las borra (`ChangeRuleCategoryAsync`, `DeleteRuleAsync`), con `RuleNotFound` nuevo en `CategorizationErrorCode`.
- `ILedgerMovementQueryService` (`LedgerMovementQueryService.cs`): cola de Clasificar (cuentas, pendientes de 25 en 25 por fecha e Id, filtro por tipo y número de pendientes con sugerencia en toda la instalación) y Movimientos (años, filas con sus opciones y totales del año completo; el filtro de categoría no toca los totales). Las sugerencias se piden a `ICategorizationService.Suggest`, no se reimplementan.
- **Por qué `ICashBookService` no tiene códigos propios:** sus excepciones (`ArgumentException`, `KeyNotFoundException`, `InvalidOperationException`) están fijadas por tests con tipo exacto, y cambiarlas obligaría a cambiar lo que comprueban. Se mantienen y las páginas las traducen como antes (mismo precedente que los importes de Cuotas).
- Estado de cuentas (`Statement`) ya era fino: solo usa `IAccountStatementReport`.

## API de cuotas (tarea 221)

`/api/v1/fee-types` y `/api/v1/fee-charges` exponen exactamente lo que hacen las páginas de `Pages/Fees`; `/api/v1/me/fees` es «mis cuotas» (política `Member`, sin id: las del socio de la sesión). Desde la tarea 243, **todas las lecturas (`GET`) usan `Policies.TreasuryRead`** (Tesorero, Secretario, Presidente y Admin) y **solo lo que cambia datos usa `Policies.Treasury`** (Tesorero y Admin).

- **Tipos:** listar (`?show=all` para incluir inactivos), ficha, alta, edición, activar/desactivar, borrar (409 si tiene cuotas), asignar a socios activos sin cuota (400 si no es mensual).
- **Cuotas:** listar con los filtros de «Quién debe qué» (sin escribir nada), exportar el mismo CSV `cuotas.csv`, ficha con pagos, alta suelta, generar por periodo, **`POST /fee-charges/ensure-due`** (genera los meses que falten hasta hoy, como el servicio diario, y devuelve `{ created }`; es idempotente), anular, formulario de pago, apuntar pago, borrar pago y deshacer la conciliación.
- **Periodo de la generación:** el cliente manda `periodStart`; el servidor resuelve el fin con `IFeePeriodCalculator` a través de `GetGenerateFormAsync`. No se acepta un rango inventado.
- **Idempotencia como la página:** activar/desactivar y borrar un tipo que no existe responden 204 (no hacen nada); borrar un pago que ya no existe también responde 204.
- **Mis cuotas:** `/api/v1/me/fees` (política `Member`, sin id) devuelve solo lo que pinta la pantalla: id, periodo, concepto, importe, vencimiento, pagado, pendiente, estado y vencida. No lleva el socio ni los pagos (ni sus notas), que la pantalla no usa.
- **Códigos de error:** los de `FeeRuleCode` salen como `fees.<codigo_en_snake_case>` (`fees.type_has_charges` → 409; `fees.member_not_found`, `fees.fee_type_not_found`, `fees.type_not_found` → 404; el resto → 400). Propios: `fees.charge_not_found`, `fees.payment_not_found`, `fees.charge_already_cancelled`, `fees.overpayment`, `fees.bank_payment`, `fees.cash_payment`, `fees.reconciliation_not_available`, `fees.charge_outside_membership`, `fees.amount_invalid`, `fees.operation_not_allowed`, `fees.not_found`.
- **Trampa:** `FeesExceptionTranslator` traduce `ArgumentException`, `KeyNotFoundException` e `InvalidOperationException` **solo** en las rutas de cuotas. Son tipos compartidos con Banco y Caja; sin ese filtro, un error de otro módulo saldría como `fees.*`.
- **Tests:** `tests/Asocia.Tests/Api/Fees/`. El CSRF se pide con el **cliente autenticado** (`FeesApiHelper`), no con el anónimo de `ApiFixture`: el token va ligado a la identidad.

## API de banco (tarea 223)

`/api/v1/bank-accounts`, `/api/v1/bank-statements`, `/api/v1/bank-movements` y `/api/v1/reconciliation` exponen exactamente lo que hacen las páginas de `Pages/Banking`. Desde la tarea 243 los `GET` piden `Policies.TreasuryRead` y las escrituras (renombrar, importar, confirmar, no-cuota, ignorar, deshacer y la confirmación masiva) `Policies.Treasury`. Los servicios de la tarea 212 no cambian.

- **Cuentas:** listar (IBAN enmascarado), ficha (IBAN completo) y renombrar (`PUT`, 204).
- **Extractos:** historial (`GET`) e importación `multipart/form-data` (`file`, `accountId`, `fromDate`, `toDate`), con el límite de 5 MB del fichero y las extensiones `.xls`, `.xlsx` y `.csv` de la página. La petición entera se corta en 8 MiB **antes de leer el formulario** (`RequestSizeLimit` del endpoint y comprobación de `Content-Length`); si se pasa, responde 413 `request.too_large` y no importa nada. Las fechas del formulario van en `yyyy-MM-dd`. Una importación correcta responde 200 con `Imported` o `AlreadyImported`; los errores de formato son 400 con `banking.statement_*` (y `row` si el parser la conoce).
- **Movimientos:** la tabla de `Index`: filtros, orden del más reciente al más antiguo, 100 por página y totales de todo lo filtrado. `kind` (`All|Income|Expense`) y `status` son enums; `from`/`to` van en `yyyy-MM-dd` (la página también acepta `dd/MM/yyyy`, la API no). No hay endpoint para borrar movimientos.
- **Revisar ingresos:** `GET /reconciliation` (página de 25 con sugerencias, `totalPending` y `confirmableCount`), buscador de socios (`/{id}/members?q=`), confirmar, no-cuota, ignorar, deshacer y masiva (`POST /confirm-all` con `accountId`, umbral fijo y todos los pendientes de la cuenta). La confirmación mantiene **una sola transacción** y el reparto entre cuotas: los hace `IReconciliationReviewService`.
- **Códigos de error:** `banking.account_not_found`, `banking.name_required`, `banking.name_too_long`, `banking.account_required`, `banking.statement_not_recognized`, `banking.statement_missing_column`, `banking.statement_invalid_date`, `banking.statement_invalid_amount`, `banking.statement_empty`, `banking.statement_invalid`, `banking.overpayment`, `banking.charge_outside_membership`, `banking.not_found`, `banking.amount_invalid`, `banking.operation_not_allowed` y los de `ReconciliationErrorCode` como `banking.<snake_case>` (404 los `*_not_found`, 409 `transaction_already_reviewed` y `already_categorized`, 400 el resto).
- **Trampa:** cada traductor se asocia a su grupo de rutas (`WithApiExceptionTranslator`), así que `FeesExceptionTranslator` ya no ve las peticiones de banco. El confirm de banco sigue capturando `FeeOverpaymentException` y `FeeChargeOutsideMembershipException` en el endpoint para responder `banking.*`; el traductor de banco traduce los códigos del módulo y las genéricas (`KeyNotFoundException`, `InvalidOperationException`, `ArgumentException`) sin filtrar por ruta.
- **Tests:** `tests/Asocia.Tests/Api/Banking/` (incluye 401 y 403 de cada endpoint). El CSRF se pide con el cliente autenticado (`BankingApiHelper`).

## API de caja (tarea 224)

`/api/v1/cash-accounts`, `/api/v1/cash-entries`, `/api/v1/ledger-categories`, `/api/v1/category-rules`, `/api/v1/ledger-movements` y `/api/v1/account-statement` exponen exactamente lo que hacen las páginas de `Pages/Ledger`, con los servicios de la tarea 213 sin ampliarlos. Desde la tarea 243 los `GET` de Caja y del libro usan `Policies.TreasuryRead` y sus escrituras `Policies.Treasury`; el Estado de cuentas es `TreasuryRead` (lo ven también Secretario y Presidente).

- **Cajas:** listar (con el saldo actual), ficha, alta, edición y activar/desactivar (204 también con un id que no existe, como la página).
- **Apuntes:** la página de Caja con los filtros (`cashAccountId`, `month` en `yyyy-MM` o `yyyy-MM-dd`, `from`, `to`, `categoryId`), filas con saldo acumulado y totales del filtro; ficha de edición, alta y edición (importe con signo: positivo entrada, negativo salida), borrado, buscador de socios (`/fee-members?q=`) y cobro de cuota en efectivo (`POST /fee-payments`; si falta la fecha se usa «hoy» en la zona de la asociación).
- **Categorías:** listar, ficha, siguiente orden (`?kind=`), alta (sin `sortOrder` usa el siguiente hueco del tipo), edición (el tipo no se cambia) y activar/desactivar.
- **Reglas:** listar, cambiar de categoría (`PUT /{id}/category`) y borrar (204 también si ya no existe).
- **Clasificar:** cola paginada de 25 (`/pending`, con `accountId`, `kind` y `pageNumber`), clasificar (aprende según `learn`), deshacer y aplicar todas las sugerencias.
- **Movimientos:** ya clasificados del año con los totales del año completo, cambiar categoría (`PUT /{id}/category`, sin aprender regla) y quitar la categoría.
- **Estado de cuentas:** `from` y `to`, o `range` (`year`, `previous`, `last12`); devuelve el informe y los totales de la cabecera. Los rangos se resuelven en el servidor con la zona de Ajustes, como la página.
- **Códigos de error:** `ledger.cash_account_not_found`, `ledger.cash_account_name_required`, `ledger.cash_account_name_too_long`, `ledger.cash_account_name_duplicate`, `ledger.cash_account_opening_date_required`, `ledger.category_not_found`, `ledger.category_name_required`, `ledger.category_name_too_long`, `ledger.category_name_duplicate`, `ledger.cash_entry_not_found`, `ledger.transaction_not_found`, `ledger.transaction_not_classifiable`, `ledger.category_inactive`, `ledger.category_kind_mismatch`, `ledger.rule_not_found`, `ledger.overpayment`, `ledger.charge_outside_membership`, `ledger.amount_invalid`, `ledger.invalid_data`, `ledger.not_found` y `ledger.operation_not_allowed`.
- **Trampa:** `CashAccountException` y `LedgerCategoryException` heredan de `InvalidOperationException`; el traductor las comprueba antes que la genérica o perderían su código. `LedgerExceptionTranslator` solo se asocia al grupo de Caja, así que `ArgumentException`/`KeyNotFoundException`/`InvalidOperationException` de una caja responden 400/404/409 sin afectar a Cuotas ni Banco.
- **Tests:** `tests/Asocia.Tests/Api/Ledger/` (incluye 401 y 403 de cada endpoint). El CSRF se pide con el cliente autenticado (`LedgerApiHelper`).

## Exportación para la gestoría (tarea 255)
- `ILedgerExportService` (`Core/Ledger/ILedgerExportService.cs`) y `LedgerExportService` (`Infrastructure/Ledger/`): una sola foto del rango con banco y caja, categoría, socio (número, nombre y NIF), estado y referencia del cobro de cuota. Hace un número fijo de consultas.
- El concepto del banco junta `Movement` y `Details` con « - »; el de caja es la descripción. Los apuntes de cajas desactivadas se exportan igual: son historia contable.
- `IsClassified` = tiene categoría o es una cuota cobrada. `NotAFee`, `Ignored` y `Unreviewed` sin categoría salen como «sin clasificar».
- La referencia del cobro es `#<PaymentId> <concepto>` (varios pagos de un mismo movimiento, separados por coma). El concepto de la cuota es neutro (`2026-03`).
- El resumen agrupa por categoría; las cuotas van en `MemberFees`, lo que no tiene categoría en `Unclassified`, y los traspasos en `Transfer` con el importe con signo (no cuentan como ingreso ni gasto).
- `LedgerExportCsvExporter` es puro y recibe las cabeceras y los valores sintéticos ya traducidos: Core no localiza. No escapa la columna de importe (un gasto empieza por `-` y Excel lo tiene que sumar); el resto pasa por la protección de fórmulas de siempre.
- API: `GET /api/v1/ledger/export` y `/summary`, `TreasuryRead`, fechas obligatorias `yyyy-MM-dd` y `?culture=ca|es`. Rango al revés → `ledger.export_range_invalid`; más de dos años → `ledger.export_range_too_long` (ambos 400). El límite es inclusivo: vale hasta `from.AddYears(2).AddDays(-1)`.
- Nombres de fichero: `contabilidad-<yyyy-MM-dd>-<yyyy-MM-dd>.csv` y `contabilidad-resumen-...csv`.
- Textos del CSV en `Resources/Ledger/LedgerText.resx` y `.ca.resx`; es el único `.resx` de Ledger.
- React: `/ledger/export`, entrada «Exportar para la gestoría» en el menú (subpágina de Caja) y en `LedgerNav`, con atajos último trimestre natural cerrado, año pasado y este año. Las descargas son enlaces directos con `culture`; la pantalla bloquea rango invertido o de más de dos años. Tests en `LedgerPages.test.tsx` (caso `ExportPage.cases.tsx`).

## Justificantes (tarea 256)

- Entidad `SupportingDocument` en `Core/Ledger`: nombre original, tipo real, tamaño, nombre aleatorio en `<DataPath>/uploads/documents/`, fecha de subida (`TimeProvider`), quién lo subió (o `Source = Email` para la 257), notas, importe y fecha opcionales y **un solo vínculo**: `BankTransactionId` o `CashEntryId`. El estado se deduce del vínculo (no hay columna) y la base de datos tiene la restricción `CK_SupportingDocuments_OneTarget` (`BankTransactionId IS NULL OR CashEntryId IS NULL`): los dos a la vez no se pueden guardar. Un movimiento puede tener varios justificantes.
- `ISupportingDocumentService` (`Core/Ledger`) y `SupportingDocumentService` (`Infrastructure/Ledger/`): subir, vincular (mover de banco a caja borra el otro vínculo; nunca los dos), desvincular, borrar (primero la fila y después el fichero, que puede faltar), listar pendientes y los de un movimiento, abrir para descargar y proponer movimientos.
- **Tipos y tamaño:** solo PDF, JPEG, PNG, HEIC y WebP, comprobados por la **firma** (`SupportingDocumentFile.DetectContentType`), nunca por la extensión ni por el `Content-Type` del navegador. La extensión en disco sale del tipo detectado. Límite por defecto 10 MB, configurable con `Asocia:SupportingDocuments:MaxBytes` (sección `SupportingDocumentOptions`); el endpoint corta la petición entera un rato antes de leer el formulario y valida el tamaño con `validation.failed` (`file: too_large`), como el extracto del banco. El servicio devuelve `documents.too_large` (413) si se le llama directamente.
- **Propuesta:** mismo importe en valor absoluto (vale el signo de gasto o ingreso) y fecha a ±10 días, banco y caja juntos; primero los que no tienen ningún justificante, después por distancia de fecha. Vuelve vacío si el justificante no tiene importe o fecha. Máximo 10 por tipo.
- **Descarga:** `GET /api/v1/documents/{id}/file` con `Content-Disposition: inline`, `X-Content-Type-Options: nosniff`, `Content-Security-Policy: default-src 'none'; sandbox` y `Cache-Control: private, no-store`. El nombre original va en la cabecera; el de disco no sale nunca.
- **API** (`Api/Documents/`, prefijo `documents.`): `GET /documents` (pendientes, o `?bankTransactionId=` / `?cashEntryId=`), `/pending`, `/{id}`, `/{id}/file`, `/{id}/proposals`; `POST /documents` (multipart), `/{id}/bank-transaction`, `/{id}/cash-entry`, `/{id}/unlink` y `DELETE /{id}`. Lecturas y descarga `TreasuryRead`; escrituras `Treasury`. Códigos: `documents.not_found`, `documents.empty_file`, `documents.too_large`, `documents.unsupported_type`, `documents.target_conflict`, `documents.target_not_found`, `documents.file_missing`, `documents.request_too_large`.
- Las listas de movimientos del banco (`BankMovementListItem.SupportingDocumentCount`) y de caja (`CashEntryRow.SupportingDocumentCount`) traen el número de justificantes con **una consulta fija más** por página, no una por fila: los tests de rendimiento siguen valiendo. En React el clip (`SupportingDocumentsButton`) solo consulta al abrir el diálogo; para el número usa el que ya trae la fila.
- La exportación para la gestoría añade la columna «Justificante» con los nombres (varios separados por coma) o «No». Las cabeceras y los valores sintéticos están en `LedgerText[.ca].resx` (`Export_Header_SupportingDocument`, `Export_Value_SupportingDocumentYes/No`).
- **Backups:** Litestream solo replica `app.db`. `uploads/documents/` (y el logo) hay que copiarlo aparte; está documentado en `docs/despliegue.md` (sección 5.1). No cambies Docker ni Litestream por esto.
- **Tests:** `tests/Asocia.Tests/Ledger/SupportingDocumentTests.cs` (firma, tamaño, vínculo único, propuesta, borrado del fichero), `tests/Asocia.Tests/Api/Documents/` (cabeceras, permisos y 401/403) y `tests/Asocia.Tests/Persistence/SupportingDocumentMigrationTests.cs` (columnas, claves ajenas y restricción). En React, `DocumentsPage.cases.tsx`.

## Buzón de justificantes por email (tarea 257)

- **Solo configuración por entorno**, sección `Inbox` (`Inbox__Imap__Host`, `Port`, `Security`, `User`, `Password`, `Folder`, `PollSeconds`, `AllowedSenders`). `InboxOptions` vive en `Infrastructure/Ledger`; sin `Host` el `BackgroundService` termina sin conectarse ni crear scopes. Nunca se guarda en la base de datos ni en el repo.
- **Abstracción para los tests:** `IInboxClient`/`IInboxSession` en `Core/Ledger` (mensaje, adjunto y carpeta destino). La implementación real es `MailKitInboxClient`; los tests usan un buzón falso y el `InboxProcessor` real contra SQLite, sin servidor IMAP.
- **El procesador (`Infrastructure/Ledger/InboxProcessor.cs`) reutiliza `ISupportingDocumentService.UploadAsync`**: mismas comprobaciones de firma, tipo y tamaño que la subida manual. No reimplementes detección de tipos aquí. El cliente MailKit corta cada adjunto en `MaxBytes + 1` para que el servicio lo rechace por tamaño sin cargar el fichero entero en memoria.
- **Autorización de remitente:** emails de socios con rol `Treasurer` o `Admin` (se consulta `MemberRoles`) más `Inbox__AllowedSenders` separados por comas. Se admite `Nombre <email>` y se normaliza a minúsculas como `Member.Email`. El remitente se puede falsificar: es un límite conocido, está documentado en `docs/despliegue.md`.
- **`SenderEmail`:** columna nueva en `SupportingDocuments` (migración `AddInboxSenderEmail`, nullable, 320) porque `UploadedByMemberId` solo identifica a los socios y la lista extra no tiene ficha. La API la expone como `senderEmail` y React la usa para «quién lo envió»; si hay socio, se prefiere su nombre (`uploadedBy`).
- **Archivado:** los aceptados van a `Asocia/Procesados` y los rechazados a `Asocia/Rechazados` (subcarpetas de la raíz del namespace personal). Si no se pueden crear o el servidor no admite MOVE, se marca `Seen`. Un mensaje sin adjuntos válidos también se archiva: no se vuelve a leer.
- **Fecha y nota:** `Date` del justificante es la fecha UTC del mensaje y `Notes` el asunto. **No se intenta leer el importe del email** (AGENTS.md lo deja para más adelante con IA). Consecuencia: `ProposeAsync` de la 256 devuelve vacío si falta el importe, así que estos justificantes llegan pendientes y se vinculan desde el movimiento; no cambies la propuesta de la 256 solo por esto.
- **Errores:** se clasifican en `connection_failed`, `authentication_failed`, `read_failed` o `unknown` (`InboxClientException`). El log solo lleva el código y el tipo de excepción: nunca contraseña, remitente, asunto ni contenido. Un fallo no tumba la app: se reintenta en la siguiente vuelta.
- **Estado:** `InboxStatusStore` es singleton en memoria (`Disabled`, `Working`, `Error`, última lectura y último error). Se expone en `GET /api/v1/settings/inbox` (política `Admin`) y se pinta en Ajustes → Asociación solo para Admin. Al reiniciar se pierde la hora; no hay migración para el estado.
- **Tests:** `tests/Asocia.Tests/Ledger/InboxTests.cs` (PDF de tesorero, remitente extra, rechazo por rol, sin adjuntos, tipo no permitido, demasiado grande, apagado, error de conexión y arranque del servicio sin Host) y `tests/Asocia.Tests/Api/Settings/InboxStatusApiTests.cs` (401/403/estado apagado).

## Presentación
- El dinero se muestra con `ChargePresentation.Money` y las fechas con `DateText.Format` (dd/MM/yyyy), con independencia de la cultura.
- Los campos de fecha usan `<date-input asp-for=...>`. Ninguna página usa `type="date"`, y hay un test que lo comprueba.
- Los filtros compactos van en una barra `.filters`. Las acciones de fila, en `td.row-actions` (botones pequeños). Los estados, con `.pill ok/warn/info`.

## Tests útiles
- Filtro: `FullyQualifiedName~Fees|FullyQualifiedName~Banking|FullyQualifiedName~Ledger`. La suite completa solo se ejecuta antes de pasar a main.
- Si añades una migración, los tests de la cadena de migraciones no usan nombres fijos (GetMigrations().Last()).
- Los .xls de prueba son **inventados** e imitan el formato de CaixaBank.
- **Cobertura de dinero repuesta en la 249** (sin Razor, contra servicios y API):
  - `Banking/Reconciliation/MonthlyReconciliationTests`: importes de varios meses, atrasos, socio sin mensualidad con una cuota puntual, confirmación masiva con meses que compiten, mes posterior a la baja, reversión del cargo virtual al fallar por sobrante y reasignación a otro socio/mes.
  - `Banking/Reconciliation/UndoCategorizedTests`: deshacer un ingreso o un gasto ya clasificado da `AlreadyCategorized` y conserva la categoría.
  - `Fees/Charges/UndoReconciliationFromChargeTests`: deshacer desde la ficha de una cuota restaura **todas** las deudas que pagó el movimiento.
  - `Banking/Reconciliation/ReconcilePerformanceTests` y `Banking/Services/BankMovementPerformanceTests`: reutilizan `CountingCommandInterceptor`; las consultas no crecen por fila (5 s de tope en Revisar ingresos).
  - `Banking/Api/BankMovementApiTextTests`: fecha valor y textos del banco (`<script>`, `&`) llegan literales en el JSON, sin entidades HTML.
  - En React, `MovementsPage.test.tsx` y `CashPage.cases.tsx` comprueban que esos textos se pintan como texto y que la fecha valor solo sale cuando difiere.
- **Trampa al sembrar deudas:** `CreateSingleAsync` no rellena `PeriodStart`. Para mirar el pendiente de una cuota puntual, búscala por `Id`; `PendingAmountAsync(memberId, periodo)` solo vale para cuotas mensuales.
