# 256 — Justificantes de gastos e ingresos (subir y vincular)

Rama `task/256-justificantes`, que sale de `react`. Zona: `docs/agentes/tesoreria.md`. **Esta tarea crea una migración**: no puede ir en paralelo con otra que también la cree.

## Contexto
La gestoría pide las facturas y tickets de los gastos. Hoy Asocia no guarda ningún fichero de los movimientos. Esta tarea crea los **justificantes**: ficheros (PDF o foto) que se suben y se **vinculan** a un movimiento del banco o a un apunte de caja. La tarea 257 hará que también lleguen solos por email; esta deja lista la base y la subida a mano.

## Hay que hacer
1. **Entidad** `SupportingDocument` (en `Core/Ledger` o un módulo `Documents` dentro de tesorería, como veas más limpio):
   - nombre original, tipo (`application/pdf`, `image/jpeg`, `image/png`, `image/heic`/`image/webp` si es fácil), tamaño, nombre interno aleatorio en disco (`<DataPath>/uploads/documents/`), fecha de subida (`TimeProvider`), quién lo subió (o «email» como origen, para la 257), notas opcionales;
   - **importe y fecha opcionales** (los rellena quien lo sube; servirán para proponer el movimiento);
   - **vínculo** opcional a un `BankTransaction` o a un `CashEntry` (uno u otro, nunca los dos; un movimiento puede tener varios justificantes);
   - estado: **pendiente** (sin vincular) o **vinculado**.
2. **Servicio** (interfaz en Core, implementación en Infrastructure): subir, vincular, desvincular, borrar (borra también el fichero), listar pendientes y los de un movimiento, y **proponer movimientos** para un justificante pendiente: mismo importe (con signo de gasto o ingreso) y fecha a ±10 días, primero los que aún no tienen justificante.
3. **Seguridad de los ficheros:**
   - límite de tamaño configurable (por defecto 10 MB) y solo los tipos de arriba, comprobando la **firma del fichero** (los primeros bytes), no solo la extensión;
   - al descargar: `Content-Disposition: attachment` (o `inline` solo para PDF e imágenes), `X-Content-Type-Options: nosniff` y una CSP que no deje ejecutar nada;
   - el nombre en disco nunca sale del nombre original (evita rutas raras).
4. **API** (`/api/v1/documents...`): leer y descargar con `TreasuryRead`; subir, vincular, desvincular y borrar con `Treasury`. Errores con código.
5. **React:**
   - En **Caja → Justificantes** (subpágina nueva del menú, `treasuryRead`): lista de pendientes con su propuesta de movimiento y botones para confirmar o elegir otro; subir (arrastrar o elegir fichero; en el móvil, la cámara con `accept="image/*,application/pdf"`).
   - En la lista de **movimientos** del banco y de caja, un icono 📎 con cuántos justificantes tiene; al pulsarlo, verlos, descargarlos, añadir o quitar.
   - Modo consulta sin `treasury`. Textos en ca y es.
6. **Exportación para la gestoría** (tarea 255): añade una columna con el nombre del justificante (o «sí/no») a cada movimiento del CSV.
7. Las **copias de seguridad** (Litestream) solo copian la base de datos: apunta en `docs/despliegue.md` que la carpeta `uploads` hay que copiarla aparte (o cómo), sin cambiar Docker ni Litestream.

## Ficheros que puede tocar
`src/Asocia.Core/{Ledger,Banking}/**`, `src/Asocia.Infrastructure/{Ledger,Banking,Persistence}/**` (una migración nueva), `src/Asocia.Web/{Api/Ledger,Api/Banking,Api/Documents,Modules,Resources}/**`, `openapi/v1.json` y el cliente generado (`npm run api:gen`), `src/Asocia.Client/src/{features/ledger,features/banking,app/navigation.ts,app/navigation.test.ts,app/layout/Sidebar.test.tsx,locales}/**`, `src/Asocia.Client/src/App.tsx`, `tests/Asocia.Tests/{Ledger,Banking,Api,Persistence}/**`, `docs/despliegue.md`, las notas de zona.

## Terminada cuando
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Ledger|FullyQualifiedName~Banking|FullyQualifiedName~Document|FullyQualifiedName~OpenApi|FullyQualifiedName~Persistence"` en verde, con tests de: tipos y firma de fichero, tamaño, cabeceras de descarga, permisos de cada rol, vincular a banco o a caja (no a los dos), propuesta por importe y fecha, borrado del fichero y la migración.
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- Todo en commits. Sin push ni merges.
