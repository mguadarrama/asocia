# 032 · Emparejar los pagos con socios y cuotas

- **Fase:** 1 · **Módulo:** Banking · **Ejecuta:** subagente OpenCode · **Revisa:** orquestador · **Rama:** `task/032-emparejamiento`, que sale de `fase-1`
- **Depende de:** 021 (`IFeeChargeService`) y 031 (movimientos importados)

## Objetivo

Para cada ingreso sin revisar, la app **propone** a qué socio y a qué deuda corresponde. El tesorero confirma, corrige, asigna a mano o lo marca como «no es una cuota». Al confirmar, se registra el pago de la deuda y la app aprende el nombre del ordenante para la próxima vez.

## Contexto
- Sección 3b del `AGENTS.md`, pasos 3 a 5. El nombre del ordenante puede estar en `Moviment` **o** en `Més dades`, así que hay que mirar las dos columnas.
- Entidades `MemberPayerAlias`, `BankTransaction` y `FeeCharge` (tarea 001), `IFeeChargeService.RecordPaymentAsync` (tarea 021) y `FeeChargeStatusCalculator`.
- Es la pantalla con más interactividad de la fase 1. **Aquí se usa htmx** (sección 2): cada fila se confirma sin recargar la página.

## Alcance

### Hay que hacer
**Motor de sugerencias** (`IPaymentMatcher`, en `Core/Banking/Matching/`)
- Es una función pura, sin base de datos. Recibe un movimiento y los candidatos (socios activos con sus alias y sus deudas pendientes) y devuelve, como mucho, las 3 mejores sugerencias ordenadas, cada una con:
  - `MemberId`;
  - las deudas propuestas (`FeeChargeIds`);
  - una puntuación de 0 a 1;
  - los motivos: `NameMatch`, `AliasMatch`, `MemberNumberInText` y `AmountMatchesCharge` / `AmountMatchesSumOfCharges`.
- **Normalización:** pasar a mayúsculas, quitar acentos y signos, quitar las palabras de tipo de movimiento (`TRANSF`, `AL`, `SEU`, `FAVOR`, `TRASPAS`, `TRANSFER`, `IMMEDIATA`, `REBUT`, `QUOTA`, `CUOTA`…) y quitar las palabras vacías de nombres (`DE`, `DEL`, `LA`, `I`, `Y`). La lista de palabras va en un fichero de datos dentro de Core, no repartida por el código, para poder ampliarla.
- **Nombre:** cuántos de los tokens del nombre y los apellidos del socio aparecen en `Movement` + `Details`. Nombre y primer apellido juntos pesan más. Se aceptan pequeñas erratas: una distancia de edición de 1 en tokens de 5 o más letras, implementada a mano, sin librerías.
- **Alias:** si un alias aprendido aparece entero en el texto, la puntuación es muy alta.
- **Número de socio:** si aparece un patrón tipo `SOCI 12`, `SOCIO 12` o `NUM 12` junto al número de un socio activo, suma.
- **Importe:** coincide con lo pendiente de una deuda del socio o con la suma de varias. En ese caso se proponen las más antiguas primero.
- Los pesos y umbrales van en una clase `MatchingWeights` con valores por defecto, para poder ajustarlos. Hay que documentar en el código por qué cada peso tiene ese valor.
- **Se sugiere, nunca se asigna sola.** Ni siquiera con puntuación 1.

**Servicio** (`IPaymentReconciliationService`)
- `ConfirmAsync(transactionId, memberId, chargeIds[], learnAlias: bool)`:
  - reparte el importe entre las deudas en el orden que se indica, con `RecordPaymentAsync`, método `BankTransfer` y `bankTransactionId`;
  - si sobra dinero, da un error, salvo que se acepte el pago de más en la última deuda;
  - marca el movimiento como `Matched`;
  - si `learnAlias` es `true`, guarda como `MemberPayerAlias` el texto del ordenante normalizado (la parte del texto que no es tipo de movimiento ni concepto). Es lo que permite reconocer «TRANSFERENCIA DE JOAN VILA» la próxima vez.
- `MarkNotAFeeAsync(transactionId)`: lo marca como `NotAFee`. Lo clasificará la fase 2.
- `IgnoreAsync(transactionId)`.
- `UndoAsync(transactionId)`: quita los pagos que generó ese movimiento y lo devuelve a `Unreviewed`.
- Los gastos (importe negativo) no se emparejan: no salen en esta pantalla.

**Página** (`Pages/Banking/Reconcile.cshtml`, política `Treasury`)
- Lista de ingresos `Unreviewed` de la cuenta, del más antiguo al más reciente.
- En cada fila: fecha, `Movement`, `Details`, importe y la mejor sugerencia (socio, deudas, puntuación y motivos con iconos o etiquetas). Además:
  - **Confirmar**: aplica la sugerencia;
  - **Otra sugerencia**: despliega las otras 2;
  - **Asignar a mano**: buscador de socio con htmx y casillas para elegir sus deudas pendientes;
  - **No es cuota**;
  - **Ignorar**.
- La casilla «Recordar este ordenante para este socio» viene marcada por defecto.
- Cada acción hace un POST con htmx que sustituye la fila por un resumen («Asignado a Marta Puig · Cuota anual 2027 · Deshacer»), sin recargar la página. **Sin JavaScript también tiene que funcionar**: el formulario hace un POST normal y redirige.
- Arriba, un contador de pendientes de revisar.
- Botón «Confirmar todas las sugerencias con puntuación ≥ X» (X configurable en la página, por defecto 0,9), con un diálogo de confirmación que dice cuántas son. Es la única operación masiva.
- Enlace a esta página desde `Pages/Banking/Index.cshtml` («N ingresos por revisar»). Es el único cambio permitido en ese fichero de la tarea 031.

### No hay que hacer
- Clasificar gastos por categoría ni el libro de caja (fase 2).
- Emparejar gastos con facturas (fase 2).

## Ficheros que puede tocar
- `src/Asocia.Core/Banking/Matching/**`
- `src/Asocia.Core/Banking/Reconciliation/**`
- `src/Asocia.Infrastructure/Banking/Reconciliation/**`
- `src/Asocia.Web/Pages/Banking/Reconcile*`
- `src/Asocia.Web/Pages/Banking/_Reconcile*` (parciales para htmx)
- `src/Asocia.Web/Pages/Banking/Index.cshtml` (**solo** el enlace)
- `src/Asocia.Web/Resources/Banking/**`
- `src/Asocia.Web/Modules/BankingModule.cs`
- `tests/Asocia.Tests/Banking/Matching/**`
- `tests/Asocia.Tests/Banking/Reconciliation/**`
- `tests/Asocia.E2E/Banking/Reconcile/**`

## Ficheros que no puede tocar
Todo lo demás. En concreto, `Fees/**`: si `IFeeChargeService` no basta, pregunta.

## Criterios de aceptación
1. «TRANSF AL SEU FAVOR» + «MARTA PUIG SOLER» por 60 €, con la socia Marta Puig Soler y una deuda de 60 €, propone a Marta y esa deuda con puntuación ≥ 0,9 y motivos `NameMatch` y `AmountMatchesCharge`. *(unitario)*
2. El nombre del ordenante en `Moviment` en lugar de en `Més dades` da la misma sugerencia. *(unitario)*
3. «QUOTA 2027 SOCI 12» propone al socio número 12. *(unitario)*
4. «MARTA PUIK SOLER» (con una errata) sigue proponiendo a Marta. *(unitario)*
5. Dos socios con el mismo apellido no generan un empate falso cuando el nombre de pila coincide con solo uno de ellos. *(unitario)*
6. 120 € con dos deudas de 60 € del mismo socio propone las dos (`AmountMatchesSumOfCharges`). *(unitario)*
7. Después de confirmar «JOAN VILA ROCA» como el socio Jordi Vila con `learnAlias`, el siguiente movimiento de «JOAN VILA ROCA» propone a Jordi con `AliasMatch`. *(integración)*
8. Al confirmar se crean los `FeePayment` con `BankTransactionId`, la deuda pasa a `Paid` y el movimiento a `Matched`. «Deshacer» lo devuelve todo al estado anterior. *(integración)*
9. **Flujo completo con navegador:**
   1. importar el extracto inventado;
   2. generar las deudas;
   3. abrir «Revisar ingresos»;
   4. confirmar una sugerencia con htmx (la fila cambia sin recargar);
   5. en «Quién debe qué» (tarea 021) esa deuda sale pagada.

   *(Playwright)*
10. Con JavaScript desactivado, la confirmación sigue funcionando. *(Playwright con `JavaScriptEnabled = false`)*
11. Una secretaria sin rol de tesorería recibe 403. *(integración)*
12. Textos en los dos idiomas.

## Tests que tienen que pasar
Los nuevos y todos los que ya existían.

## Al terminar
Lista de comprobación del `docs/tasks/README.md`. En el resumen, incluye una tabla con los pesos finales de `MatchingWeights`.
