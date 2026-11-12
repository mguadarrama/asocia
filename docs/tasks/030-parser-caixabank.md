# 030 · Parser del extracto de CaixaBank

- **Fase:** 1 · **Módulo:** Banking · **Ejecuta:** subagente OpenCode · **Revisa:** orquestador · **Rama:** `task/030-parser-caixabank`, que sale de `fase-1`
- **Depende de:** 001

## Objetivo

Implementar `IBankStatementParser` para el extracto `.xls` de CaixaBank, con tests sobre un fichero **inventado** que imite exactamente su formato.

## Contexto
- Sección 3b del `AGENTS.md`: formato del extracto.
- La interfaz `IBankStatementParser` viene de la tarea 001.
- **Ya se ha comprobado que el extracto real es un `.xls` binario (OLE2/BIFF8, firma `D0 CF 11 E0 A1 B1 1A E1`) y no un HTML con otra extensión.**
- **Regla de datos reales:** nunca tendrás acceso al extracto real ni debes buscarlo. Si te encuentras cualquier `.xls` fuera de `tests/**/Fixtures/`, no lo abras y avisa al orquestador.

## Formato que hay que leer
- **Fila 1:** `Moviments del compte <IBAN> (CCC: ...)`. De aquí sale el IBAN, normalizado sin espacios y en mayúsculas.
- **Fila 2:** `Imports expressats en euros`.
- **Fila 3:** cabeceras `Data`, `Data valor`, `Moviment`, `Més dades`, `Import` y `Saldo`. Las columnas se localizan **por el nombre de la cabecera**, no por su posición, comparando sin acentos y sin distinguir mayúsculas.
- **Filas 4 y siguientes:** movimientos, del más reciente al más antiguo. Se acaba en la primera fila vacía.
- **Fechas:** pueden venir como fecha de Excel (número o `DateTime`) o como texto `dd/MM/yyyy`. Hay que aceptar las dos formas.
- **Importes:** pueden venir como número o como texto con formato español (`-1.234,56`). Hay que aceptar las dos formas. Positivo si es ingreso y negativo si es gasto.
- `Saldo` puede faltar; en ese caso se deja en `null`.
- `Movement` y `Details`: se quitan los espacios de los extremos y se dejan tal cual (sin normalizar; eso lo hace el emparejamiento).

## Alcance

### Hay que hacer
- `CaixaBankXlsParser` en `Infrastructure/Banking/Parsers/`, con `Key = "caixabank"`, usando **ExcelDataReader** y `System.Text.Encoding.CodePages` (registrando `CodePagesEncodingProvider`).
- Para poder hacer tests unitarios sin ficheros, la lógica se separa en dos partes:
  - `CaixaBankRowParser`: recibe las filas como `IReadOnlyList<object?[]>` y devuelve el `ParsedStatement`;
  - la lectura del `.xls`, que convierte el fichero en esas filas.
- `CanParse`: devuelve `true` si el fichero empieza por la firma OLE2 y la primera celda empieza por `Moviments del compte`. Tiene que dejar el stream en la posición 0.
- **Errores claros** (`BankStatementFormatException`), con el número de fila cuando aplique, para: falta alguna cabecera, una fecha que no se entiende, un importe que no se entiende o un fichero que no es `.xls`. Los mensajes del parser van en inglés y para el log; la tarea 031 los traduce para la interfaz por tipo de error. Para eso hay que añadir a la excepción un código, un enum `BankStatementErrorCode` en `Infrastructure/Banking` (no se toca el contrato de Core). Si eso no fuera posible, pregunta.
- Registrar el parser en `AddBanking()` como `IBankStatementParser`.

**Fichero inventado de prueba**
- `tests/Asocia.Tests/Fixtures/Banking/caixabank-sample.xls`, generado con un script que se sube al repositorio, `tests/Asocia.Tests/Fixtures/Banking/generate-caixabank-sample.ps1`:
  - escribe un CSV o un HTML con los datos inventados;
  - lo convierte a `.xls` (formato `MS Excel 97`) con LibreOffice en modo *headless* (`soffice --headless --convert-to xls:"MS Excel 97"`). LibreOffice está instalado en la máquina de desarrollo y **no** es una dependencia de la app.
- Contenido inventado:
  - IBAN `ES00 0000 0000 0000 0000 0000`;
  - unas 15 filas, del 10/01/2027 al 28/02/2027, en orden descendente;
  - tipos de `Moviment` reales (`TRANSF AL SEU FAVOR`, `TRASPAS`, `TRANSFER IMMEDIATA`, `REBUT`) y algunas filas con un nombre de persona inventado directamente en `Moviment`;
  - conceptos en `Més dades` del estilo `QUOTA 2027 SOCI 12`, `MARTA PUIG SOLER` o `FACTURA AIGUA`;
  - ingresos y gastos, y un saldo coherente fila a fila;
  - **dos filas idénticas salvo el saldo** (dos pagos iguales el mismo día).
- Si con LibreOffice no se consigue un `.xls` que lea ExcelDataReader, o las fechas salen como texto en lugar de fecha, documenta lo que pasa y los tests de `CaixaBankRowParser` cubren las dos formas. Pregunta antes de buscar otra herramienta.

**Test opcional con un extracto real (local)**
- `CaixaBankRealStatementTests`:
  - solo se ejecuta si existe la variable de entorno `ASOCIA_REAL_STATEMENT` con la ruta de un fichero (`Skip` si no existe; en CI no existe nunca);
  - comprueba que se lee sin errores y que el saldo es coherente fila a fila: saldo anterior + importe = saldo;
  - muestra en la salida del test **solo totales**: número de filas, cuántos ingresos y cuántos gastos, rango de fechas y si se ha encontrado IBAN (sí o no). **Nunca** conceptos, nombres, importes sueltos ni el IBAN.

  Este test lo ejecutará el orquestador en local, nunca el subagente.

### No hay que hacer
- Guardar movimientos en la base de datos ni detectar duplicados (tarea 031).
- Parsers de otros bancos.

## Ficheros que puede tocar
- `src/Asocia.Infrastructure/Banking/**`
- `src/Asocia.Web/Modules/BankingModule.cs` (**solo** registrar el parser)
- `tests/Asocia.Tests/Banking/Parsers/**`
- `tests/Asocia.Tests/Fixtures/Banking/**`

## Ficheros que no puede tocar
Todo lo demás, incluidos los contratos de `src/Asocia.Core/Banking/`.

## Criterios de aceptación
1. El fichero inventado se lee entero: IBAN `ES0000000000000000000000`, número de filas correcto y primer y último movimiento correctos. *(integración)*
2. `CanParse` devuelve `true` con el fichero inventado y `false` con un `.xlsx`, un PDF o un texto, y siempre deja el stream en la posición 0. *(unitario)*
3. Las filas con fechas o importes en número y en texto dan el mismo resultado. *(unitarios sobre `CaixaBankRowParser`)*
4. Las cabeceras en otro orden se siguen leyendo. Si falta `Import`, se lanza un error con código `MissingColumn`. *(unitarios)*
5. Una fecha que no se entiende en la fila 7 da un error con `RowNumber = 7`. *(unitario)*
6. Las dos filas idénticas salvo el saldo dan dos `ParsedTransaction` distintas. *(integración)*
7. El test con el extracto real se salta cuando no está la variable de entorno. *(se ve en la salida de `dotnet test`)*

## Tests que tienen que pasar
Los nuevos y todos los que ya existían.

## Al terminar
Lista de comprobación del `docs/tasks/README.md`. En el resumen, indica cómo se regenera el fichero inventado y qué tipo de celda dejó LibreOffice en fechas e importes.
