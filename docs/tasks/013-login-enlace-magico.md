# 013 · Login con enlace mágico

- **Fase:** 1 · **Módulo:** Auth · **Ejecuta:** subagente OpenCode · **Revisa:** orquestador · **Rama:** `task/013-login-enlace-magico`, que sale de `fase-1`
- **Depende de:** 011 (cola de emails real)

## Objetivo

Que los socios entren en la app solo con su email: escriben el email, reciben un enlace de un solo uso que caduca en unos 15 minutos y la sesión les dura semanas en ese dispositivo. Sin contraseñas. Solo pueden entrar los emails de socios activos.

## Contexto
- Fila «Login» de la sección 2 del `AGENTS.md`.
- `MagicLinkToken`, `Member.SecurityStamp`, el esquema de cookies y las políticas vienen de la tarea 001.
- `IEmailQueue` e `IEmailComposer` vienen de la tarea 011.

## Alcance

### Hay que hacer
**Configuración** (`AuthOptions`, sección `Auth`)

| Clave | Por defecto | Notas |
|---|---|---|
| `Auth:MagicLinkMinutes` | `15` | |
| `Auth:SessionDays` | `30` | |
| `Auth:PublicBaseUrl` | | URL pública para construir los enlaces. **No se usa la cabecera `Host` de la petición**, porque se puede falsificar para mandar enlaces a otro dominio |
| `Auth:BootstrapAdminEmail` | | ver «Primer administrador» |

**Pedir el enlace** (`Pages/Auth/Login.cshtml`)
- El usuario escribe su email y la página responde **siempre** con el mismo mensaje («Si este email está en el registro, recibirás un enlace»), exista o no, para no revelar quién es socio.
- Si el email es de un socio activo:
  1. genera 32 bytes aleatorios (`RandomNumberGenerator`) codificados en base64url;
  2. guarda solo su SHA-256 en `MagicLinkToken`;
  3. encola el email con prioridad `High` y categoría `magic-link`, en el `PreferredCulture` del socio.
- **Límite de peticiones:**
  - como máximo 3 enlaces por email cada 15 minutos (se cuentan en la base de datos);
  - como máximo 10 peticiones por IP cada 15 minutos (con el rate limiter de ASP.NET Core, que es parte del framework).

  Si se supera, se muestra el mismo mensaje genérico y no se encola nada.

**Usar el enlace** (`Pages/Auth/Verify.cshtml?token=...`)
- **Por GET no se consume el token:** se muestra una página con el botón «Entrar», que hace un POST. Así, los antivirus y las previsualizaciones de los clientes de correo, que abren los enlaces, no gastan el token.
- El POST comprueba que el hash existe, no está usado, no ha caducado y que el socio sigue activo. Después marca `UsedAtUtc`, crea la cookie con los claims `NameIdentifier`, `Role` y `SecurityStamp`, y redirige a `returnUrl` si es una URL local o, si no, a la portada.
- Un enlace caducado o ya usado lleva a una página clara con un botón para pedir otro.

**Sesión**
- Cookie deslizante de `SessionDays` días.
- En `OnValidatePrincipal`, como máximo una vez cada 5 minutos por cookie, se recarga el socio: si está de baja o su `SecurityStamp` ha cambiado, se cierra la sesión; si sus roles han cambiado, se renuevan los claims.

**Salir** (`Pages/Auth/Logout.cshtml`): solo por POST, con antiforgery.

**Primer administrador**
- Al arrancar, si no hay ningún socio con rol `Admin` y `Auth:BootstrapAdminEmail` está configurado:
  - si ya hay un socio con ese email, se le da el rol `Admin`;
  - si no, se crea un socio mínimo con ese email, número 1 si está libre (o el siguiente), nombre «Administrador» y fecha de alta hoy, y se le da el rol `Admin`.
- Se escribe en el log. Así se puede entrar en una instalación nueva.

**Limpieza:** un `BackgroundService` diario que borra los tokens caducados de más de 7 días.

**Interfaz**
- En la cabecera, «Entrar» o «Salir» y el nombre del socio, con una *view component* `LoginStatus` en `Pages/Auth/`. En `_Layout.cshtml` solo se añade la línea que la invoca.
- Email del enlace: asunto «Tu enlace para entrar en <nombre de la asociación>», un botón y un texto que explique que caduca en N minutos y que, si no lo has pedido, puedes ignorarlo.

### No hay que hacer
- Contraseñas, Google ni 2FA.
- Gestión de dispositivos.

## Ficheros que puede tocar
- `src/Asocia.Core/Auth/**`
- `src/Asocia.Infrastructure/Auth/**`
- `src/Asocia.Web/Auth/**` (**sin** cambiar `Policies.cs` ni `ICurrentMember`)
- `src/Asocia.Web/Pages/Auth/**`
- `src/Asocia.Web/Resources/Auth/**`
- `src/Asocia.Web/Modules/AuthModule.cs`
- `src/Asocia.Web/Pages/Shared/_Layout.cshtml` (**solo** la línea de `LoginStatus`)
- `src/Asocia.Web/appsettings*.json` (**solo** la sección `Auth`)
- `tests/Asocia.Tests/Auth/**`
- `tests/Asocia.E2E/Auth/**`

## Ficheros que no puede tocar
Todo lo demás. El esquema de autenticación de test de la tarea 001 se mantiene para los tests de otros módulos.

## Criterios de aceptación
1. **Flujo completo con un navegador real:**
   1. la socia escribe su email;
   2. el test lee el enlace del `FakeEmailTransport`;
   3. lo abre y pulsa «Entrar»;
   4. queda dentro y su nombre aparece en la cabecera.

   *(Playwright)*
2. Un email desconocido muestra el mismo mensaje y no encola nada. *(integración)*
3. Un enlace usado dos veces falla la segunda vez. Un enlace abierto después de 16 minutos (`FakeTimeProvider`) falla. *(integración)*
4. Un GET a `/Auth/Verify` no consume el token. *(integración)*
5. En la base de datos solo está el hash, nunca el token en claro. *(integración)*
6. Un socio con sesión abierta al que dan de baja pierde la sesión en la siguiente validación. *(integración)*
7. Las peticiones de más se cortan: la cuarta petición de enlace para el mismo email en 15 minutos no encola nada. *(integración)*
8. Con `BootstrapAdminEmail` configurado y la base de datos vacía, se crea un administrador que puede entrar. *(integración)*
9. Un `returnUrl` externo (`https://evil.example`) se ignora. *(integración)*
10. El email del enlace sale en catalán si el socio tiene `PreferredCulture = ca`. *(integración)*

## Tests que tienen que pasar
Los nuevos en `Asocia.Tests/Auth` y `Asocia.E2E/Auth`, y todos los que ya existían.

## Al terminar
Lista de comprobación del `docs/tasks/README.md`.
