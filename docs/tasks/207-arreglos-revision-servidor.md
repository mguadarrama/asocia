# 207 — Arreglos de la revisión 209 en el servidor

Rama `task/207-arreglos-revision-servidor`, que sale de `react`. **Método obligatorio:** en cada punto, primero un test que reproduzca el fallo (en rojo), después el arreglo (en verde). Si al escribir el test ves que el fallo no existe, no cambies nada y explícalo.

## 1. Peticiones GET que crean cuotas (media)
- `GET` de la lista de cuotas (`Api/Fees/FeesEndpoints.cs`, hacia la línea 300) y de Revisar ingresos (`Api/Banking/BankingEndpoints.cs`, hacia la 427, que pasa por `ReconciliationReviewService.cs`, hacia la 194) llaman a la generación de cuotas mensuales (`EnsureCharges…`). Un GET no debe escribir.
- **Arreglo:**
  - quita la generación de esos GET de la API;
  - añade `POST /api/v1/fee-charges/ensure-due` (política Treasury, idempotente, protegido por CSRF), que genera las cuotas mensuales que falten hasta hoy y devuelve cuántas ha creado;
  - las sugerencias de Revisar ingresos ya tratan el mes que todavía no existe como cuota virtual (tarea 059). Comprueba que siguen funcionando sin esa generación.
- **Las páginas Razor no se tocan**: se retirarán.
- Documenta el endpoint en `docs/agentes/api.md` y en las notas de Tesorería. Explica que React lo llama al abrir esas pantallas y que el trabajo diario (`RecurringFeeHostedService`) lo sigue haciendo una vez al día.

## 2. Límite de tamaño de la subida del extracto (baja)
- `POST /api/v1/bank-statements` comprueba el tamaño del fichero (5 MiB) después de leer el formulario, y no limita la petición completa (la página Razor tenía 8 MiB con `[RequestSizeLimit]`).
- **Arreglo:** limita el cuerpo de esa petición a 8 MiB **antes de leerlo** (metadatos de límite de tamaño del endpoint, o `IHttpMaxRequestBodySizeFeature`, y los límites del formulario) y conserva los 5 MiB del fichero. Haz lo mismo con la subida del logo (1 MiB de fichero; un límite de petición razonable, por ejemplo 2 MiB) y con la importación CSV de socios (2 MB).
- Test: una petición multipart de más de 8 MiB, con un fichero pequeño y otras partes grandes, se rechaza con un código (`request.too_large`, 413) y no se procesa.

## 3. «Mis cuotas» devuelve datos que no hacen falta (baja)
- `GET /api/v1/me/fees` (`FeesEndpoints.cs`, hacia la 633, y `FeesMapping.cs`, hacia las 37 y 57) incluye notas y detalles de pagos que la pantalla no usa.
- **Arreglo:** un DTO propio para el socio, solo con lo que pinta React: periodo, concepto, importe, pagado, pendiente, estado y el resumen. Mira `src/Asocia.Client/src/features/fees` para saber qué usa.
- Test: una nota inventada en un pago no aparece en el JSON.
- Regenera `openapi/v1.json` y, **solo en este caso**, ejecuta `npm run api:gen` y ajusta los tipos de `src/Asocia.Client/src/features/fees/` (la pantalla «Mis cuotas») para que `npm run build` y `npm test` pasen.

## 4. Diagnóstico SMTP sin sanear (baja)
- `OutboxProcessor.cs` (hacia las líneas 154-170) guarda el texto de error del servidor SMTP (hasta 1000 caracteres) y escribe el email del destinatario en el log. Después, `GET /api/v1/email/outbox` devuelve ese texto.
- **Arreglo:**
  - guarda un **código estable** de error (por ejemplo `smtp.rejected`, `smtp.timeout`, `smtp.auth_failed` o `smtp.unknown`) y, como mucho, un texto corto y saneado, sin direcciones de email;
  - el log usa el `OutboxId`, nunca el email;
  - la API devuelve el código, y el texto saneado si lo guardas.
  - Si hace falta una columna nueva, **puedes crear una migración**: solo una, sin editar las que ya existen, y que funcione con los datos que ya hay. Si te basta con sanear el campo que ya existe, mejor.
- **Cola de emails en React:** si `src/Asocia.Client/src/features/email` (o la de settings) pinta ese texto, ajústala para que muestre el código traducido. Añade las claves en es y ca en `common.json`, bajo `errors.smtp`.

## Ficheros que puedes tocar
`src/Asocia.Web/Api/{Fees,Banking,Settings,Members,Email}/**`, `src/Asocia.Infrastructure/{Fees,Banking,Email}/**`, `src/Asocia.Core/{Fees,Banking,Email}/**`, `src/Asocia.Infrastructure/Persistence/**` (solo si haces la migración del punto 4), `src/Asocia.Client/openapi/v1.json`, `src/Asocia.Client/src/api/schema.d.ts` (generado), `src/Asocia.Client/src/features/{fees,email,settings}/**` (solo lo necesario para los puntos 3 y 4), `src/Asocia.Client/src/locales/{es,ca}/common.json`, `tests/Asocia.Tests/**` (sin tocar `Support`) y `docs/agentes/*.md`.

## Terminada cuando
- `dotnet build` termina sin avisos.
- Pasa `dotnet test --filter "FullyQualifiedName~Api|FullyQualifiedName~Fees|FullyQualifiedName~Banking|FullyQualifiedName~Email|FullyQualifiedName~Persistence"`.
- Pasan `npm run build`, `npm test` y `npm run check:colors` en `src/Asocia.Client`.
- Todo está en commits. No hagas push ni merges.
