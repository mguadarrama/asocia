# 011 · Cola de emails (outbox) y envío por SMTP

- **Fase:** 1 · **Módulo:** Email · **Ejecuta:** subagente OpenCode · **Revisa:** orquestador · **Rama:** `task/011-email-outbox`, que sale de `fase-1`
- **Depende de:** 001

## Objetivo

Todos los emails de la app se guardan primero en una cola en la base de datos (`OutboxMessage`) y un proceso en segundo plano los envía por SMTP:
- respetando un **límite de envíos por día**;
- dando **prioridad** a los enlaces mágicos;
- reintentando con espera si el envío falla.

Nunca se pierde un email.

## Contexto
- Fila «Email» de la sección 2 del `AGENTS.md`.
- Las interfaces `IEmailQueue` e `IEmailTransport` y la entidad `OutboxMessage` vienen de la tarea 001.
- Funciona con cualquier proveedor SMTP. Los de referencia son Brevo y Scaleway TEM, y también vale Gmail con contraseña de aplicación. **Nada del código puede depender de un proveedor concreto.**

## Alcance

### Hay que hacer
**Configuración** (`EmailOptions`, sección `Email`, se rellena con variables de entorno):

| Clave | Ejemplo | Notas |
|---|---|---|
| `Email:Smtp:Host` | `smtp-relay.example.org` | |
| `Email:Smtp:Port` | `587` | |
| `Email:Smtp:Security` | `StartTls` | `StartTls`, `SslOnConnect` o `None` |
| `Email:Smtp:User` | | |
| `Email:Smtp:Password` | | |
| `Email:FromAddress` | `no-reply@example.org` | obligatorio |
| `Email:FromName` | | si está vacío, se usa el nombre de la asociación |
| `Email:ReplyTo` | | si está vacío, se usa el `ContactEmail` de la asociación |
| `Email:DailyLimit` | `300` | `0` = sin límite |
| `Email:MaxAttempts` | `5` | |

Si falta `Host` o `FromAddress` al arrancar en `Production`, se escribe un aviso claro en el log y no se envía nada. Los emails se quedan en la cola, así que **la app tiene que arrancar igualmente**.

**Cola y envío**
- `EfEmailQueue : IEmailQueue`: inserta un `OutboxMessage` en estado `Pending`.
- `SmtpEmailTransport : IEmailTransport` con MailKit: pone `From` y `Reply-To` por separado y envía el email multiparte, con versión de texto y HTML.
- `OutboxDispatcher : BackgroundService`, que despierta cada `Email:PollSeconds` (por defecto 15) segundos y además cuando se encola un email (con un `Channel` o una señal).
  - Elige los mensajes `Pending` cuyo `NotBeforeUtc` ya ha pasado, por orden de `Priority` y después de `CreatedAtUtc`.
  - **Límite diario:** cuenta los mensajes `Sent` del día actual en la zona horaria de la asociación. Cuando se llega al límite, no envía nada más hasta el día siguiente, ni siquiera los de prioridad `High`. En ese caso escribe un aviso en el log, porque el proveedor también los rechazaría.
  - **Si un envío falla:** suma uno a `Attempts`, guarda `LastError` (sin datos sensibles) y pone `NotBeforeUtc` con espera exponencial (1, 5, 30 y 120 minutos). Al llegar a `MaxAttempts` el mensaje pasa a `Failed`.
  - Envía de uno en uno, sin paralelismo, porque SQLite solo admite un escritor y los volúmenes de una asociación son pequeños.
  - Toda la lógica de tiempo usa `TimeProvider`.
- **Plantillas:** un layout de email HTML sencillo con el nombre de la asociación y un pie que explique por qué el socio recibe el email, con textos en `EmailText.resx` y `EmailText.ca.resx`. Se expone un `IEmailComposer`, para que los demás módulos generen el HTML y el texto a partir de un título, unos párrafos y un botón opcional, en el idioma del socio. La interfaz se define en `Core/Email`. Como es nueva y solo la usa este módulo y sus clientes, se puede añadir aquí.
- **Página de estado** `Pages/Email/Outbox.cshtml` (política `Admin`): pendientes, enviados hoy, límite y fallidos, con la lista de los últimos 100 fallidos y un botón «Reintentar» que los devuelve a `Pending`. Se muestran el destinatario y el asunto, **nunca el cuerpo** (puede llevar un enlace mágico).
- Entrada de menú «Emails», con política `Admin`.

### No hay que hacer
- Enviar emails de ningún módulo (lo hará cada módulo).
- Seguimiento de aperturas, ni nada parecido.

## Ficheros que puede tocar
- `src/Asocia.Core/Email/**`
- `src/Asocia.Infrastructure/Email/**`
- `src/Asocia.Web/Pages/Email/**`
- `src/Asocia.Web/Resources/Email/**`
- `src/Asocia.Web/Modules/EmailModule.cs`
- `src/Asocia.Web/appsettings*.json` (**solo** la sección `Email`, sin secretos)
- `tests/Asocia.Tests/Email/**`
- `tests/Asocia.E2E/Email/**`

## Ficheros que no puede tocar
Todo lo demás. En concreto, `tests/*/Infrastructure/**`: si el `FakeEmailTransport` necesita cambios, pregunta.

## Criterios de aceptación
1. Un email encolado se envía y queda como `Sent` con `SentAtUtc`. *(integración con `FakeEmailTransport`)*
2. Con `DailyLimit = 3` y 5 emails encolados, hoy se envían 3. Al avanzar el reloj al día siguiente (en la zona horaria de la asociación), se envían los otros 2. *(integración con `FakeTimeProvider`)*
3. Con 10 emails `Bulk` en cola y uno `High` encolado después, el `High` sale primero. *(integración)*
4. Si el transporte falla, se aplica la espera exponencial y, después de `MaxAttempts` intentos, el mensaje queda como `Failed`. *(integración)*
5. El email llega con `From` y `Reply-To` distintos cuando se configuran así. *(unitario sobre el `MimeMessage` que genera el transporte)*
6. Sin configuración SMTP la app arranca y los emails se quedan como `Pending`. *(integración)*
7. Un socio sin rol `Admin` recibe 403 en `/Email/Outbox`. *(integración)*
8. La página de estado muestra lo pendiente y lo fallido, y «Reintentar» funciona. *(Playwright)*
9. Textos en los dos idiomas.

## Tests que tienen que pasar
Los nuevos en `Asocia.Tests/Email` y `Asocia.E2E/Email`, y todos los que ya existían.

## Al terminar
Lista de comprobación del `docs/tasks/README.md`.
