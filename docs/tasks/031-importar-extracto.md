# 031 · Importar el extracto sin duplicados

- **Fase:** 1 · **Módulo:** Banking · **Ejecuta:** subagente OpenCode · **Revisa:** orquestador · **Rama:** `task/031-importar-extracto`, que sale de `fase-1`
- **Depende de:** 030

## Objetivo

Que el tesorero suba el extracto, la app guarde cada movimiento **sin duplicados** (aunque el extracto se solape con otro anterior) y el tesorero vea la lista de movimientos de cada cuenta.

## Contexto
- Sección 3b del `AGENTS.md`, pasos 1 y 2.
- Entidades `BankAccount`, `BankStatementImport` y `BankTransaction` (tarea 001).
- El parser de CaixaBank y los códigos de error vienen de la tarea 030.

## Alcance

### Hay que hacer
**Huella del movimiento** (`TransactionFingerprint`, en `Core/Banking`)
- `SHA-256(hex)` de `IBAN | BookingDate | ValueDate | Amount (en céntimos) | Balance (en céntimos o vacío) | Movement normalizado | Details normalizado | n`.
- Normalizar es: quitar los espacios de los extremos, juntar los espacios repetidos en uno y pasar a mayúsculas sin acentos.
- `n` es el número de ocurrencia (0, 1, 2…) de esa misma combinación **dentro del mismo fichero**. Sirve para que dos movimientos idénticos de un mismo extracto no se confundan, y como cada extracto lista los movimientos en el mismo orden, el mismo movimiento recibe la misma `n` en dos extractos que se solapan.
- Unitarios: el mismo movimiento en dos extractos da la misma huella; dos movimientos que se diferencian en el saldo dan huellas distintas; dos filas idénticas (también en el saldo) dentro de un fichero dan huellas distintas.

**Servicio de importación** (`IBankStatementImporter`, en `Core/Banking` + `Infrastructure/Banking`)
1. Elige el parser con `CanParse`. Si ninguno lo reconoce, error «formato no reconocido».
2. Calcula el SHA-256 del fichero. Si ese mismo fichero ya se importó, avisa («ya importado el dd/MM/yyyy») y no hace nada.
3. Busca la `BankAccount` por IBAN y, si no existe, la crea con `DisplayName` = los últimos 4 dígitos del IBAN. Si el fichero no tiene IBAN, hay que elegir la cuenta en el formulario.
4. Inserta solo los movimientos cuya huella no existe en esa cuenta y cuenta los nuevos y los duplicados. Todo en una sola transacción.
5. Guarda la `BankStatementImport` con los totales. Los movimientos nuevos quedan como `Unreviewed`.

**Páginas** (política `Treasury`, en `Pages/Banking/`)
- `Import`:
  - subida del fichero: como máximo 5 MB, extensiones `.xls`, `.xlsx` y `.csv` (la extensión solo filtra; el formato lo decide el parser);
  - el resultado se muestra en la misma página: cuenta, rango de fechas, nuevos y duplicados;
  - los errores se muestran traducidos según su código, por ejemplo «Fila 7: fecha no válida»;
  - el fichero subido **no se guarda en el disco**: se procesa en memoria.
- `Index`: movimientos de una cuenta (selector si hay varias), con filtros por fechas, ingresos o gastos y estado, y búsqueda de texto en `Movement` y `Details`. Por defecto se muestran los más recientes primero, paginados de 100 en 100. Los importes negativos van en rojo.
- `Imports`: historial de importaciones, con fecha, quién la hizo, nombre del fichero y totales.
- `Accounts`: lista de cuentas, con la posibilidad de cambiar el `DisplayName`. El IBAN sale enmascarado (`ES•• •••• … 1234`) en las listas y completo solo en la ficha de la cuenta.
- Entrada de menú «Banco», con política `Treasury`.

### No hay que hacer
- Emparejar ni clasificar movimientos (tarea 032 y fase 2).
- Guardar el fichero original.

## Ficheros que puede tocar
- `src/Asocia.Core/Banking/**` (servicios nuevos; **ni las entidades ni `IBankStatementParser`**)
- `src/Asocia.Infrastructure/Banking/**` (salvo `Parsers/`, que es de la tarea 030 y solo se lee)
- `src/Asocia.Web/Pages/Banking/**`
- `src/Asocia.Web/Resources/Banking/**`
- `src/Asocia.Web/Modules/BankingModule.cs`
- `tests/Asocia.Tests/Banking/Import/**`
- `tests/Asocia.Tests/Banking/Fingerprint/**`
- `tests/Asocia.E2E/Banking/Import/**`
- `tests/Asocia.Tests/Fixtures/Banking/**` (solo para **añadir** ficheros inventados, por ejemplo un segundo extracto que se solape con el primero, generados con el script de la tarea 030)

## Ficheros que no puede tocar
Todo lo demás.

## Criterios de aceptación
1. **Flujo con navegador:**
   1. el tesorero sube el extracto inventado;
   2. ve «15 nuevos, 0 duplicados»;
   3. los movimientos aparecen en la lista.

   *(Playwright)*
2. Subir el mismo fichero otra vez avisa de que ya está importado y no crea nada. *(integración)*
3. Un segundo extracto inventado que se solapa con el primero (mitad de movimientos comunes y mitad nuevos) crea solo los nuevos. *(integración)*
4. Las dos filas idénticas salvo el saldo se guardan como dos movimientos. *(integración)*
5. Un fichero que no es un extracto muestra un error traducido y no crea nada. *(integración)*
6. Si algo falla a mitad de la importación, no queda ningún movimiento a medias (transacción). *(integración, forzando un fallo)*
7. Una secretaria sin rol de tesorería recibe 403 en `/Banking/*`. *(integración)*
8. El IBAN sale enmascarado en las listas. *(integración)*
9. Textos en los dos idiomas.

## Tests que tienen que pasar
Los nuevos y todos los que ya existían.

## Al terminar
Lista de comprobación del `docs/tasks/README.md`.
