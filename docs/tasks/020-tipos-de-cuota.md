# 020 · Tipos de cuota

- **Fase:** 1 · **Módulo:** Fees · **Ejecuta:** subagente OpenCode · **Revisa:** orquestador · **Rama:** `task/020-tipos-de-cuota`, que sale de `fase-1`
- **Depende de:** 001

## Objetivo

Que el tesorero configure las cuotas de su asociación: de ingreso, periódicas (anual, semestral, trimestral o mensual) y extraordinarias, con su importe. **Ningún importe ni nombre de cuota va en el código:** cada asociación pone los suyos.

## Contexto
- Sección 1 del `AGENTS.md`: cuotas de ingreso, periódicas y extraordinarias; el ejercicio es el año natural.
- Entidad `FeeType` y política `Treasury` (tarea 001).

## Alcance

### Hay que hacer
- Páginas (política `Treasury`):
  - `Pages/Fees/Types/Index.cshtml`: lista de tipos de cuota, con un filtro para ver los activos (por defecto) o todos;
  - `Create` y `Edit`.
- Campos: nombre, tipo (`Entry`, `Periodic` o `Extraordinary`), periodicidad (solo si es `Periodic`; si no, `None`), importe por defecto (> 0, con 2 decimales como máximo) y descripción.
- Los importes se escriben y se muestran con la cultura actual: `12,50 €` tanto en castellano como en catalán. Hay que aceptar `12,50` y `12.50` al escribirlos.
- Validación: una cuota `Periodic` necesita una periodicidad distinta de `None`, y las otras tienen que tener `None`.
- **Desactivar en lugar de borrar.** Un tipo con deudas no se puede borrar, solo desactivar. Un tipo sin deudas se puede borrar, previa confirmación.
- Servicio `IFeePeriodCalculator` en `Core/Fees`: dada una periodicidad y un año, devuelve los periodos (inicio y fin). Por ejemplo, `Quarterly` de 2027 da 4 periodos, de 1/1 a 31/3 y así sucesivamente. Lo usa la tarea 021. Va con tests unitarios.
- Entrada de menú «Cuotas», con política `Treasury`. Es la entrada general del módulo: la tarea 021 añadirá aquí sus subpáginas, sin crear una entrada nueva.
- Página `Pages/Fees/Index.cshtml` con enlaces a «Tipos de cuota» y, para la tarea 021, a «Deudas». Este segundo enlace queda oculto si la página aún no existe; se puede dejar comentado para que la 021 lo active.

### No hay que hacer
- Generar deudas ni registrar pagos (tarea 021).

## Ficheros que puede tocar
- `src/Asocia.Core/Fees/**` (servicios nuevos; **las entidades ni `FeeChargeStatusCalculator`, no**)
- `src/Asocia.Infrastructure/Fees/**`
- `src/Asocia.Web/Pages/Fees/Index.cshtml`
- `src/Asocia.Web/Pages/Fees/Types/**`
- `src/Asocia.Web/Resources/Fees/**`
- `src/Asocia.Web/Modules/FeesModule.cs`
- `tests/Asocia.Tests/Fees/Types/**`
- `tests/Asocia.Tests/Fees/Periods/**`
- `tests/Asocia.E2E/Fees/Types/**`

## Ficheros que no puede tocar
Todo lo demás.

## Criterios de aceptación
1. El tesorero crea «Cuota anual» (`Periodic`, `Annual`, `60,00 €`) y aparece en la lista con el importe bien formateado. *(Playwright)*
2. Una cuota `Periodic` sin periodicidad da un error de validación. *(integración)*
3. `12.50` y `12,50` se guardan las dos como 12,50 €. *(integración)*
4. Un tipo con deudas no se puede borrar y sí desactivar. *(integración, creando la deuda con `TestData`)*
5. `IFeePeriodCalculator` da los periodos correctos para todas las periodicidades, incluido febrero en un año bisiesto. *(unitarios)*
6. Un socio sin rol recibe 403. *(integración)*
7. Textos en los dos idiomas.

## Tests que tienen que pasar
Los nuevos y todos los que ya existían.

## Al terminar
Lista de comprobación del `docs/tasks/README.md`.
