# 257 — Buzón de justificantes por email (IMAP)

Rama `task/257-buzon-justificantes`, que sale de `react` **después de integrar la 256**. Zona: `docs/agentes/tesoreria.md`. Sin migración salvo que haga falta guardar el estado del buzón (si hace falta, una sola y pequeña).

## Contexto
Decisión de `AGENTS.md` (sección 2, «Justificantes por email»): cada instalación puede tener un buzón dedicado (por ejemplo `facturas@dominio`). Alguien de tesorería hace una foto del ticket o reenvía la factura a ese correo, y aparece en Asocia como **justificante pendiente** (tarea 256), con la propuesta de movimiento.

## Hay que hacer
1. **Configuración por variables de entorno** (nunca en la base de datos ni en el repo): `Inbox__Imap__Host`, `Port`, `Security`, `User`, `Password`, `Folder` (por defecto `INBOX`), `PollSeconds` (por defecto 300). Sin `Host`, el buzón está apagado y no se arranca nada. Añádelas a `.env.example` y a `docs/despliegue.md`.
2. **Servicio en segundo plano** (`BackgroundService`) que cada `PollSeconds`:
   - se conecta por IMAP con **MailKit** (ya aprobado; sin dependencias nuevas), lee los mensajes **no leídos** y, de cada uno, guarda los **adjuntos** PDF o imagen como justificantes pendientes (con el servicio de la 256: mismas comprobaciones de tipo, firma y tamaño), con origen «email», el remitente, el asunto como nota y la fecha del mensaje;
   - si el mensaje no trae adjuntos válidos, lo ignora;
   - después **mueve** el mensaje a una carpeta `Asocia/Procesados` (o lo marca como leído si no se pueden crear carpetas), para no procesarlo dos veces;
   - errores de conexión: los registra (sin contraseñas ni contenido) y reintenta en la siguiente vuelta; nunca tumba la app.
3. **Solo remitentes autorizados:** se aceptan mensajes cuyo remitente sea el email de un socio con rol de **Tesorero o Admin** (y una lista extra opcional en `Inbox__AllowedSenders`, separada por comas). El resto se mueve a `Asocia/Rechazados` sin guardar nada. Ojo: el remitente se puede falsificar; apúntalo en la documentación como límite conocido.
4. **Visibilidad:** en **Caja → Justificantes**, los que llegaron por email se distinguen (icono o etiqueta «por email» y quién lo envió). En **Ajustes** (solo Admin) una línea de estado del buzón: apagado / funcionando / último error y hora de la última lectura.
5. **Tests** con un servidor IMAP falso o una interfaz delante del cliente IMAP (lo que resulte más sencillo y fiable): mensaje con PDF de un remitente autorizado → justificante; remitente no autorizado → rechazado; sin adjuntos → ignorado; fichero de tipo no permitido → ignorado; buzón apagado → no arranca.

## Ficheros que puede tocar
`src/Asocia.Core/Ledger/**` (o donde dejó la 256 los justificantes), `src/Asocia.Infrastructure/{Ledger,Email,Persistence}/**`, `src/Asocia.Web/{Api/Ledger,Api/Documents,Api/Settings,Modules,Resources}/**`, `openapi/v1.json` y el cliente generado, `src/Asocia.Client/src/{features/ledger,features/settings,locales}/**`, `tests/Asocia.Tests/**` de esos módulos, `.env.example`, `docs/despliegue.md`, las notas de zona.

## Terminada cuando
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Ledger|FullyQualifiedName~Document|FullyQualifiedName~Inbox|FullyQualifiedName~Settings|FullyQualifiedName~OpenApi"` en verde.
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- Todo en commits. Sin push ni merges.
