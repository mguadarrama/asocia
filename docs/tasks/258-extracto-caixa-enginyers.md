# 258 — Importar el extracto de Caixa d'Enginyers

Rama `task/258-extracto-caixa-enginyers`, que sale de `react`. Zona: `docs/agentes/tesoreria.md`. **Sin migración.**

## Contexto
Hasta ahora Asocia solo importa el extracto de CaixaBank (`CaixaBankXlsParser`, sección 3b de `AGENTS.md`). La segunda entidad que usará Asocia trabaja con **Caixa d'Enginyers**, que exporta los movimientos con otro formato. El importador ya está preparado: cada banco es una implementación de `IBankStatementParser` y `BankStatementImporter` elige la que devuelve `true` en `CanParse`. **No se toca** el emparejamiento, la huella (`TransactionFingerprint`) ni el contrato `IBankStatementParser`.

## Formato del fichero (visto en un extracto real; los datos de aquí son inventados)
- Extensión `.xls`, pero **no es un Excel**: es **HTML** (generado por OpenOffice, `<META NAME=ProgId content=Excel.Sheet>`), codificado en **windows-1252** (lo declara un `<META ... charset=windows-1252>`). Empieza con saltos de línea y luego `<html`. Una sola `<table>`, todo en celdas `<td>` (no hay `<th>`).
- Cada fila empieza con una **celda vacía** (columna A vacía).
- Filas de cabecera (columna B = etiqueta, columna C = valor):
  - `Número de compte` → `ES00 0000 0000 0000 0000 0000  (COMPTE CORRENT)`: IBAN con espacios, un espacio duro (`&nbsp;`) y el tipo de cuenta entre paréntesis.
  - `Titulars` → nombre del titular (no se guarda).
  - `Saldo` → saldo actual, formato `1.234,56`.
  - `Data des de` y `Data fins a` → `dd/MM/yyyy`.
- Una fila vacía y luego la cabecera de movimientos: `DATA D'OPERACIÓ`, `CONCEPTE`, `DATA VALOR`, `IMPORT`, `SALDO`.
- Movimientos: fechas `dd/MM/yyyy`; importes y saldos con **coma decimal y punto de miles** (`-1.234,56`), negativos con `-` y positivos sin `+`. **Orden: del más antiguo al más reciente** (al revés que CaixaBank). El saldo de cada fila es el anterior más el importe. Varios movimientos el mismo día. Al final, una fila vacía.
- `CONCEPTE` lleva el tipo y, después de `:`, la contraparte o el texto. Tipos vistos: `TRASPAS A COMPTE DE:`, `TRANSF CTE DE:`, `TRASPAS A:`, `TRANSFERENCIA A:`, `COMISSIÓ ...`, `COM.EMISSIÓ ...`, `DEBIT ...`, `XEC ...`.

## Hay que hacer
1. **`CaixaEnginyersHtmlParser`** en `Infrastructure/Banking/Parsers/`, que implemente `IBankStatementParser` (`Key` = `caixa-enginyers`, `DisplayName` = `Caixa d'Enginyers`):
   - `CanParse`: devuelve `true` solo si el contenido es HTML **y** contiene la cabecera `DATA D'OPERACIÓ` / `CONCEPTE` / `IMPORT`. Deja el stream en la posición 0. No debe aceptar el `.xls` de CaixaBank ni al revés (test).
   - Leer el HTML **sin dependencias nuevas** (nada de HtmlAgilityPack ni AngleSharp): un lector sencillo de `<tr>`/`<td>` que decodifique entidades HTML (`WebUtility.HtmlDecode`) y quite etiquetas internas. Usa la codificación declarada en el `<meta>` (windows-1252 por defecto, con `System.Text.Encoding.CodePages`, ya aprobado).
   - IBAN: el de `Número de compte`, sin espacios ni `&nbsp;` ni el texto entre paréntesis.
   - Cada movimiento a `ParsedTransaction`: `BookingDate` = `DATA D'OPERACIÓ`, `ValueDate` = `DATA VALOR`, `Amount`, `Balance` = `SALDO`, `RowNumber` = número de fila en el fichero. **`Movement`** = el tipo (el texto antes del primer `:`, o la primera palabra si no hay `:`) y **`Details`** = el resto (la contraparte), para que el emparejamiento con socios mire el nombre como hace con CaixaBank.
   - `Transactions` en el orden del fichero (como dice el contrato). Comprueba que la cadena de saldos cuadra; si no, error de formato con la fila.
   - Errores con `BankStatementFormatException` y el código que toque (fecha o importe inválido con número de fila, falta la cabecera, falta el IBAN), igual que el parser de CaixaBank.
2. **Registro** en `BankingModule` (una línea más, junto a la de CaixaBank).
3. **Interfaz:** si la pantalla de importación limita la extensión o nombra a CaixaBank, que acepte los dos bancos (el `.xls` de los dos) y diga «CaixaBank o Caixa d'Enginyers» (ca y es). El banco se detecta solo: no hace falta elegirlo.
4. **Fixture de test inventada**, generada desde el test o guardada en `tests/` como fichero pequeño: mismo formato (HTML windows-1252, celda vacía inicial, cabecera, `&nbsp;`, acentos de `OPERACIÓ` y `COMISSIÓ`), con IBAN, nombres e importes **inventados**. **Nunca** se copia ni se lee para copiar ningún extracto real (`AGENTS.md`, sección 4).
5. **Doc:** en `AGENTS.md` no (lo actualiza el orquestador); en las notas de zona y en `docs/despliegue.md` o la guía de uso, una línea de qué bancos se pueden importar.

## Ficheros que puede tocar
`src/Asocia.Infrastructure/Banking/Parsers/**`, `src/Asocia.Web/Modules/BankingModule.cs`, `src/Asocia.Web/Resources/Banking/**`, `src/Asocia.Client/src/{features/banking,locales}/**`, `tests/Asocia.Tests/Banking/**`, `tests/Asocia.E2E/**` (solo si añade un E2E de importación), `docs/despliegue.md`, las notas de zona.

## No puede tocar
`IBankStatementParser`, `TransactionFingerprint`, el emparejamiento, el `DbContext` ni las migraciones.

## Terminada cuando
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Banking"` en verde, con tests de: detección (acepta su formato y rechaza el de CaixaBank, y CaixaBank rechaza el suyo), IBAN limpio, fechas, importes con miles y negativos, `Movement`/`Details` separados por `:`, orden del fichero, saldo que no cuadra, cabecera que falta, **reimportar un extracto que se solapa sin duplicar** y emparejamiento de un ingreso `TRANSF CTE DE: <nombre de socio inventado>` con su socio.
- En `src/Asocia.Client`, si se toca: `npm run build`, `npm test` y `npm run check:colors` en verde.
- Todo en commits. Sin push ni merges.
