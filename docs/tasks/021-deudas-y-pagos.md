# 021 · Deudas y pagos

- **Fase:** 1 · **Módulo:** Fees · **Ejecuta:** subagente OpenCode · **Revisa:** orquestador · **Rama:** `task/021-deudas-y-pagos`, que sale de `fase-1`
- **Depende de:** 012 (socios) y 020 (tipos de cuota y periodos)

## Objetivo

Que el tesorero genere las deudas de los socios (por ejemplo, la cuota anual de todos los activos), registre pagos hechos a mano (efectivo, tarjeta…) y vea **quién debe qué**.

## Contexto
- Entidades `FeeCharge` y `FeePayment`, `FeeChargeStatusCalculator` (tarea 001) e `IFeePeriodCalculator` (tarea 020).
- Los pagos que llegan por el banco los asigna la tarea 032. Esta tarea tiene que dejar listo un servicio de dominio que la 032 pueda reutilizar.

## Alcance

### Hay que hacer
**Servicio `IFeeChargeService`** (en `Core/Fees` e `Infrastructure/Fees`)
- `GenerateForPeriodAsync(feeTypeId, periodStart, periodEnd, dueDate, amount, concept)`:
  - crea una deuda para cada socio que estaba activo en `periodStart`;
  - es **idempotente**: no duplica deudas, gracias al índice único;
  - devuelve cuántas deudas ha creado y cuántos socios ya la tenían.
- `CreateSingleAsync(memberId, feeTypeId, amount, dueDate, concept)`: para cuotas de ingreso y extraordinarias.
- `RecordPaymentAsync(chargeId, amount, paidOn, method, bankTransactionId?, notes?)`: admite pagos parciales.
  - Un pago que supera lo pendiente se rechaza con un error claro, salvo que se marque como aceptado de forma explícita (`allowOverpayment`).
  - **La tarea 032 usará este método.**
- `RemovePaymentAsync(paymentId)`: para deshacer errores. Solo lo pueden hacer tesorería, presidencia o administración.
- `CancelAsync(chargeId, reason)`: anula o condona una deuda.

**Páginas** (política `Treasury`, en `Pages/Fees/Charges/`)
- `Generate`: elegir un tipo periódico, un año y un periodo de la lista de `IFeePeriodCalculator`, con el importe (por defecto el del tipo), el concepto (por defecto `<nombre del tipo> <periodo>`) y la fecha de vencimiento. Antes de confirmar hay una vista previa: «Se crearán N deudas, M socios ya la tienen».
- `Create`: deuda suelta para un socio (cuota de ingreso o extraordinaria).
- `Index` («Quién debe qué»):
  - tabla de deudas, con filtros por estado (pendientes y parciales por defecto), tipo, periodo y socio;
  - columnas: socio, concepto, importe, pagado, pendiente, vencimiento y estado (vencida en rojo);
  - totales arriba;
  - exportación a CSV, con el mismo formato que la tarea 012.
- `Details`: una deuda con sus pagos, y los botones «Registrar pago», «Eliminar pago» y «Anular deuda».
- En la ficha del socio de la tarea 012 **no se toca nada**. Si se quiere enlazar, se añade una página `Pages/Fees/Charges/ByMember.cshtml?memberId=` con sus deudas y sus pagos, que la fase 3 reutilizará para el área del socio.
- Activar el enlace a «Deudas» en `Pages/Fees/Index.cshtml`.

### No hay que hacer
- Emparejar movimientos del banco (tarea 032).
- Enviar avisos de deuda por email (fase 5).
- Bajas automáticas por impago: es una decisión de la Junta, no de la app.

## Ficheros que puede tocar
- `src/Asocia.Core/Fees/**` (servicios nuevos; **las entidades ni `FeeChargeStatusCalculator`, no**)
- `src/Asocia.Infrastructure/Fees/**`
- `src/Asocia.Web/Pages/Fees/Charges/**`
- `src/Asocia.Web/Pages/Fees/Index.cshtml` (**solo** el enlace)
- `src/Asocia.Web/Resources/Fees/**`
- `src/Asocia.Web/Modules/FeesModule.cs`
- `tests/Asocia.Tests/Fees/Charges/**`
- `tests/Asocia.E2E/Fees/Charges/**`

## Ficheros que no puede tocar
Todo lo demás. En concreto, las páginas de `Members` y de `Fees/Types`.

## Criterios de aceptación
1. Con 3 socios activos y 1 de baja, generar la «Cuota anual 2027» crea 3 deudas. Generarla otra vez crea 0 e informa de que 3 ya la tenían. *(integración)*
2. Un socio dado de alta el 1 de julio no recibe la deuda del primer trimestre de ese año. *(integración)*
3. Pago parcial de 20 € sobre una deuda de 60 €: queda `PartiallyPaid` con 40 € pendientes. Un pago de 40 € más la deja en `Paid`. *(integración)*
4. Un pago de más se rechaza si no se marca `allowOverpayment`. *(integración)*
5. Una deuda anulada no cuenta en los totales de «Quién debe qué». *(integración)*
6. **Flujo con navegador:**
   1. el tesorero genera la cuota anual;
   2. ve las 3 deudas pendientes;
   3. registra un pago en efectivo;
   4. el total pendiente baja.

   *(Playwright)*
7. Una secretaria sin rol de tesorería recibe 403 en `Fees/Charges/*`. *(integración)*
8. Textos en los dos idiomas.

## Tests que tienen que pasar
Los nuevos y todos los que ya existían.

## Al terminar
Lista de comprobación del `docs/tasks/README.md`. En el resumen, documenta la firma final de `IFeeChargeService`, porque la tarea 032 depende de ella.
