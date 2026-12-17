# 260 — Recibos en PDF generados en el servidor

> Dependencias `PDFsharp` + `MigraDoc` (licencia MIT) **aprobadas por el usuario el 2026-12-17** y anotadas en la tabla de `AGENTS.md`.

Rama `task/260-recibos-pdf`, que sale de `react`. Zona: `docs/agentes/tesoreria.md`. **Esta tarea crea una migración**: no puede ir en paralelo con otra que también la cree.

## Contexto
La cooperativa (y cualquier entidad) quiere dar a cada socio un **recibo** de lo que ha pagado (cuotas, aportaciones). Decisión del usuario: se generan **solos, en el servidor**, sin depender del navegador. No es una factura (no lleva IVA ni entra en Verifactu: sección 3 de `AGENTS.md`); es un justificante de pago.

## Hay que hacer
1. **Entidad `Receipt`** (en `Core/Fees`):
   - **número correlativo por año** (`2026-0001`…), único, que nunca se reutiliza;
   - a qué cuota (`FeeCharge`) y a qué pagos (`FeePayment`) corresponde, fecha de emisión (`TimeProvider`);
   - **copia de los datos** en el momento de emitirlo (nombre y NIF de la entidad, nombre, número y NIF del socio, concepto, periodo, importe, fecha y forma de pago), para que el recibo no cambie si luego cambian los datos;
   - estado **emitido** o **anulado** (con fecha y motivo). **Nunca se borra**: si un pago se deshace, el recibo se anula y, si se vuelve a pagar, se emite otro con número nuevo.
2. **Emisión automática:** cuando una cuota queda **pagada del todo** (por banco, caja o a mano), se emite su recibo en la misma operación o justo después, sin intervención. Si el pago se quita y la cuota deja de estar pagada, el recibo se anula. Que sea idempotente: una cuota pagada tiene como mucho un recibo emitido.
   - Para las cuotas ya pagadas antes de esta tarea: una acción de Tesorería «Emitir recibos pendientes» (no se emiten solos al migrar).
   - **Año del número:** el de la **fecha de emisión**, no el del periodo de la cuota. Una cuota de 2026 pagada en enero de 2027 lleva un número de 2027.
   - **Anulación a mano con la cuota aún pagada:** no se reemite solo. El recibo nuevo, con otro número, sale al usar «Emitir recibos pendientes».
3. **PDF** con `PDFsharp` + `MigraDoc`, generado en el servidor al descargar (a partir de la copia de datos; no hace falta guardar el fichero):
   - A4, logo de la entidad si hay, «Recibo nº», datos de la entidad y del socio, concepto, periodo, importe en número, fecha y forma de pago, y la marca **ANULADO** si lo está.
   - En el idioma del socio (ca o es), con los textos en los `.resx` del módulo.
   - Fuentes incluidas en el ensamblado o resueltas sin depender de las fuentes del sistema (la imagen Docker es Linux sin fuentes): comprobar que funciona en el contenedor.
4. **API:** el socio descarga **solo los suyos** (`Member`); Tesorería ve, descarga y anula todos (`TreasuryRead` para ver, `Treasury` para anular y emitir pendientes). Descarga con `Content-Disposition: attachment; filename=recibo-2026-0001.pdf`. Errores con código.
5. **React:**
   - En **Mi área → Cuotas**, junto a cada cuota pagada, «Descargar recibo».
   - En la ficha de cuotas del socio y en Tesorería, el recibo de cada cuota, su estado y «Anular» (con motivo, `treasury`).
   - Textos en ca y es.
6. **Envío por email:** **fuera de esta tarea** (la cola de emails aún no admite adjuntos). Se deja apuntado en las notas de zona.

## Ficheros que puede tocar
`src/Asocia.Core/Fees/**`, `src/Asocia.Infrastructure/{Fees,Persistence}/**` (una migración nueva), `src/Asocia.Web/{Api/Fees,Api/Me,Modules,Resources/Fees}/**`, `Directory.Packages.props` o el `.csproj` de Infrastructure (solo para añadir PDFsharp y MigraDoc), `openapi/v1.json` y el cliente generado, `src/Asocia.Client/src/{features/fees,features/me,locales}/**`, `tests/Asocia.Tests/{Fees,Api,Persistence}/**`, las notas de zona.

## Terminada cuando
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Fees|FullyQualifiedName~Receipt|FullyQualifiedName~OpenApi|FullyQualifiedName~Persistence"` en verde, con tests de: numeración correlativa por año sin huecos ni repetidos, emisión al pagar del todo (banco, caja, a mano), no emite en pagos parciales, anulación al quitar el pago, reemisión con número nuevo, copia de datos que no cambia, el PDF se genera y empieza por `%PDF`, permisos (un socio no descarga recibos de otro) y la migración.
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- Todo en commits. Sin push ni merges.
