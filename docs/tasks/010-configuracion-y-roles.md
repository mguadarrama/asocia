# 010 · Configuración de la asociación y roles

- **Fase:** 1 · **Módulo:** Settings · **Ejecuta:** subagente OpenCode · **Revisa:** orquestador · **Rama:** `task/010-configuracion-y-roles`, que sale de `fase-1`
- **Depende de:** 001

## Objetivo

Que un administrador pueda configurar los datos de su asociación (nombre, logo, idioma por defecto…) y asignar los roles (tesorero, secretario, presidente y administrador) a los socios. **Nada de esto puede estar escrito en el código:** cada asociación pone lo suyo.

## Contexto
- Entidades `AssociationSettings` y `MemberRole`, la interfaz `IAssociationSettingsProvider` y la política `Policies.Admin` (tarea 001).
- En la fase 3 llegarán los cargos de la Junta con mandatos y fechas. Estos roles son solo **permisos** dentro de la app.

## Alcance

### Hay que hacer
**Configuración**
- `DbAssociationSettingsProvider` en `Infrastructure/Settings/`, que sustituye al stub de la tarea 001. **Tiene que seguir registrado como singleton**, porque lo usa el proveedor de cultura de `RequestLocalizationOptions`. Para acceder a la base de datos, abre un scope con `IServiceScopeFactory` en cada lectura sin caché; no inyectes `AsociaDbContext` directamente. Lee la fila `Id = 1`, guarda el resultado en caché en memoria e invalida la caché al guardar. Si la fila no existe, la crea con los valores por defecto: nombre «Asocia», `DefaultCulture` sacado de `Asocia:DefaultCulture` y `TimeZoneId = Europe/Madrid`.
- Página `Pages/Settings/Association.cshtml` (política `Admin`) para editar nombre, nombre corto, NIF, email de contacto, idioma por defecto (`es`/`ca`), zona horaria (desplegable de `TimeZoneInfo.GetSystemTimeZones()`, con `Europe/Madrid` primero) y logo.
- Logo: solo PNG, JPEG o SVG, de 1 MB como máximo. Se guarda en `<DataPath>/uploads/logo-<guid>.<ext>` y borra el anterior. Se sirve en `/settings/logo` con caché. **Un SVG se sirve con `Content-Security-Policy: script-src 'none'`**, para evitar XSS a través de la imagen.
- La cabecera del layout muestra el nombre corto (o el nombre) y el logo de la asociación. Para eso se registra una *view component* `AssociationBrand` en `Pages/Settings/`, y el layout solo la invoca. Es el **único** cambio permitido en `_Layout.cshtml`: una línea.
- El idioma por defecto de la interfaz sale de esta configuración. El selector de idioma de cada usuario sigue teniendo prioridad.

**Roles**
- Página `Pages/Settings/Roles.cshtml` (política `Admin`), con la lista de socios activos que tienen algún rol, un buscador de socios por nombre, número o email, y casillas para dar o quitar cada rol.
- Al cambiar los roles de un socio: se cambia su `SecurityStamp` y se añade una entrada `RolesChanged` a su `MemberHistoryEntry`.
- **No se puede dejar la asociación sin administradores:** quitar el rol `Admin` al último administrador da un error claro.
- Entradas de menú, registradas en `AddSettings()`: «Configuración» y «Roles», con política `Admin`.

### No hay que hacer
- Alta de socios (es de la tarea 012). En los tests, los socios se crean con `TestData`.
- Cargos con mandatos (fase 3).
- Configuración de SMTP: va en el `.env`, no en la web.

## Ficheros que puede tocar
- `src/Asocia.Core/Settings/**`
- `src/Asocia.Infrastructure/Settings/**`
- `src/Asocia.Web/Pages/Settings/**`
- `src/Asocia.Web/Resources/Settings/**`
- `src/Asocia.Web/Modules/SettingsModule.cs`
- `src/Asocia.Web/Pages/Shared/_Layout.cshtml` (**solo** la línea que invoca `AssociationBrand`)
- `tests/Asocia.Tests/Settings/**`
- `tests/Asocia.E2E/Settings/**`

## Ficheros que no puede tocar
Todo lo demás. Si el `RequestCultureProvider` de la tarea 000 no se puede adaptar desde `SettingsModule.cs`, pregunta antes de tocarlo.

## Criterios de aceptación
1. Un administrador cambia el nombre de la asociación y el nuevo nombre aparece en la cabecera de todas las páginas. *(Playwright)*
2. Un administrador sube un logo PNG y aparece en la cabecera. Un fichero `.exe` renombrado a `.png` se rechaza (se comprueba la firma del fichero, no solo la extensión). *(integración)*
3. Con `DefaultCulture = ca` y sin cookie de idioma, la interfaz sale en catalán. *(integración)*
4. Un socio sin rol `Admin` recibe 403 en `/Settings/Association` y `/Settings/Roles`, y no ve esas entradas en el menú. *(integración + Playwright)*
5. Un administrador hace tesorera a la socia Marta Puig, y ella ve las entradas con política `Treasury` (con una entrada de prueba en el test). *(Playwright)*
6. No se puede quitar el rol `Admin` al último administrador. *(integración)*
7. Al cambiar los roles cambia el `SecurityStamp` y queda una entrada en el historial. *(integración)*
8. Todos los textos están en `SettingsText.resx` y `SettingsText.ca.resx`.

## Tests que tienen que pasar
Los nuevos en `Asocia.Tests/Settings` y `Asocia.E2E/Settings`, y todos los que ya existían.

## Al terminar
Lista de comprobación del `docs/tasks/README.md`.
