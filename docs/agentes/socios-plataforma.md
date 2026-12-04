# Zona: Socios y plataforma

Registro de socios, roles, login con enlace mágico, ajustes, RGPD y emails. Primero lee [README.md](README.md).

## Decisiones del usuario (no cambiar sin preguntar)
- **Cada asociación instala su copia** y configura nombre, logo, idioma, plazos y cuotas. Nada de una asociación concreta va en el código.
- **Login solo con enlace mágico**: sin contraseñas, sin Google y solo para emails del registro. Sesión de semanas por dispositivo.
- **El email es la llave del login** y es único entre todos los `Members` (socios y cuentas técnicas). Al cambiarlo se invalida la sesión.
- **El administrador no tiene por qué ser socio** (tarea 052): puede ser una cuenta técnica.

## Socios
- `Member.IsActive` es `LeftOn == null`. La baja es lógica: nunca se borra un socio con historial.
- **La ficha no guarda fecha de nacimiento ni dirección** (tarea 055): se quitaron del modelo, de la base de datos, de la interfaz y del CSV por **minimización de datos (decisión del usuario)**. Tampoco hay regla ni distintivo de menores: la asociación ha decidido que no tiene socios menores. Los CSV antiguos que traen esas columnas se siguen importando; la vista previa avisa una vez de que se ignoran.
- `MemberNumber` es nullable: un socio siempre lo tiene (lo exige `MemberRules`); una cuenta técnica nunca. El índice único es filtrado (`MemberNumber IS NOT NULL`), así que las cuentas técnicas no chocan entre ellas.
- Reglas puras en `Core/Members/MemberRules.cs`; unicidad y escrituras en `Infrastructure/Members/MemberRegistryService.cs`. Si añades una regla, devuelve un `MemberRuleCode`: la API lo convierte en código y React lo traduce (`errors.members.*` / `errors.validation.*`), nunca el servidor en frases.
- `JoinedOn` no es nullable. Una cuenta técnica guarda ahí su fecha de creación y **no se muestra**; convertir un socio en cuenta técnica la reescribe.
- **Filtro central: `MemberQueryExtensions.OnlyRealMembers()`** (`Infrastructure/Members/MemberQueryExtensions.cs`). Úsalo en cualquier consulta que espere socios: listas, exportación, contadores, generación de cuotas, emparejador, caja, «Quién debe qué», retención. La fase de asambleas lo reutilizará.
- La importación CSV valida contra todos los emails: si el email es de una cuenta técnica da `EmailBelongsToSystemAccount`, no «ya existe».
- El CSV de ejemplo y los tests usan datos inventados. Nunca subas extractos, emails ni DNIs reales.

## Servicios de socios (tarea 210)
- **La API de socios y la ficha de React no usan `AsociaDbContext`.** Llaman a servicios y devuelven DTOs.
- `IMemberDirectoryService` (`Infrastructure/Members/MemberDirectoryService.cs`): lecturas con records de presentación (`MemberSummary`, `MemberDetails`…), nunca entidades. `ListAsync` (filtros, orden natural de alias y paginación), `ExportAsync`, `GetDetailsAsync` (ficha, historial, nombres de quien actuó, cuotas pendientes, plazo RGPD y si se puede convertir), `GetCreateFormAsync`, `GetEditFormAsync` (incluye `CanEditEmail` según quién actúa), `GetLeaveFormAsync` (meses que se anularán), `GetRejoinFormAsync` y `GetMemberAsync`.
- `IMemberEnrollmentService` (`Infrastructure/Members/MemberEnrollmentService.cs`): alta y edición completas. `RegisterAsync` y `UpdateRegistrationAsync` guardan la cuota mensual, generan los meses que falten e invitan si toca. Reutiliza `IMemberRegistryService`, `IRecurringFeeService` e `IMemberInvitationService`; el registro no se tocó para no cambiar su constructor (hay tests que lo crean a mano).
- `IMemberRegistryService`: mantiene sus escrituras y añade comandos (`MemberLeaveCommand`, `MemberLeaveUpdateCommand`, `MemberRejoinCommand`) y `CanConvertToSystemAccountAsync` / `ConvertToSystemAccountAsync`. La regla del email de un cargo sigue en `UpdateAsync` (`EmailRequiresBoard`) y `ChangeEmailAsync` aplica solo el email reutilizando la edición completa.
- `IMemberAnonymizer.AnonymizeAsync(MemberAnonymizationCommand)`: revalida el número de socio escrito (`MemberAnonymizationError.NumberMismatch`). La ficha lo comprueba antes para enseñar el error en el sitio de siempre; el servicio es la última puerta.
- Códigos nuevos: `MemberRuleCode.RecurringFeeTypeInvalid`, `RecurringFeeAmountPositive` y `RecurringFeeAmountDecimals` (se traducen en `MemberForm.cs` con textos que ya existían) y `MemberAnonymizationError.NumberMismatch`.
- Los permisos están en los endpoints (políticas). Si la regla depende de quién actúa, el servicio recibe `actorIsBoard` y `byMemberId` (para que el historial guarde quién cambió la ficha).
- `MemberInvitationService` vive en `src/Asocia.Web/Members` (no en Infrastructure): usa los `.resx` del módulo. El enlace de la invitación apunta a `/app/login?email=…` y el aviso de privacidad a `/app/privacy`.

## Cuentas técnicas (tarea 052)
- `Member.IsSystemAccount = true`, sin número, sin cuota y **solo con rol Admin**. Los cargos de Junta (tesorero, secretario, presidente) son de socios: intentar ponérselos desde Roles da un error traducido.
- Viven en `Infrastructure/Members/SystemAccountService.cs` (servicio estático, sin DI): alta, activar/desactivar, borrar y convertir. Devuelve `SystemAccountError`; la API lo convierte en código y React lo traduce.
- **Alta**: nombre y email obligatorios; email único entre todos los `Members`; crea el rol Admin y la entrada de historial.
- **Desactivar** = `LeftOn` (quita el acceso: el enlace mágico solo se emite para activos). No se puede desactivar ni borrar la propia cuenta ni dejar la instalación sin ninguna Admin activa.
- **No se gestionan desde Socios:** cualquier id suyo en `/api/v1/members` (ficha, editar, baja, corregir baja, reingreso) da **404** con `OnlyRealMembers()`. En el servicio, `LeaveAsync` devuelve `SystemAccount` y `RejoinAsync` lanza el mismo código; la invitación por id también exige un socio real. Solo se administran en Ajustes → Roles.
- **Borrar** solo si no hay cuotas, pagos, apuntes, importaciones, revisiones, reglas ni historial ajeno enlazado. Si los hay, solo se puede desactivar. Se borran con ella sus roles, enlaces mágicos, alias e historial.
- **Convertir** un socio con rol Admin y sin cuotas, pagos ni apuntes: pierde número, cuota y fechas; conserva el rol Admin. La ficha enseña el botón (con confirmación) y `CanConvertAsync` decide. Es el camino para el administrador inicial de instalaciones existentes.
- **Arranque** (`BootstrapAdminInitializer`): si el email no existe crea una cuenta técnica; si ya es socio, solo le da el rol Admin, sin convertirlo.

## Roles y permisos
- `AppRole`: Treasurer, Secretary, President, Admin. Ser socio activo con email implica el permiso básico y no se guarda.
- Políticas en `PlatformModule`: `Member` (autenticado), `Treasury` (Treasurer, Admin), `TreasuryRead` (Treasurer, Secretary, President, Admin), `Secretary` (Secretary, Admin), `Board` (los cuatro), `SettingsRead` (President, Admin) y `Admin`. El Presidente y el Secretario consultan la tesorería pero no la operan (tarea 243).
- `IRoleAssignmentService.SetRolesAsync` cambia el `SecurityStamp`, guarda el historial (solo nombres de campos, nunca valores) y **no deja quitar el Admin al último administrador activo**.
- **El email de quien tiene cargo lo puede cambiar cualquier cargo de la Junta** (tarea 243): en la edición normal (`Secretary`) y en `PUT /members/{id}/email` (`Board`). El servicio lo revalida (`EmailRequiresBoard`) porque la petición se puede manipular. El Secretario edita el resto de la ficha y el email de los socios sin rol; el Tesorero y el Presidente solo pueden cambiar el email de alguien con cargo (con la edición normal no entran).
- Una cuenta técnica nunca debe perder el Admin: la página rechaza cualquier combinación distinta de `[Admin]`.

## Login, sesiones y SecurityStamp
- Flujo: `/app/login` pide el enlace → cola en memoria → email con token de un uso (15 min) → `/app/auth/verify` guarda el token y espera a «Entrar» → el POST consume. El GET no consume: los antivirus que abren el enlace no lo gastan. Sin sesión, la cookie redirige a `/app/login?returnTo=…`. Desde la tarea 242b no hay páginas `/Auth/*`: el email y la API son el único camino.
- Límite de 3 enlaces por email cada 15 minutos. El token se guarda como hash; nunca en claro ni en el log.
- `SecurityStamp` invalida sesiones: se renueva al cambiar email, al dar de baja, al desactivar una cuenta, al cambiar roles y al anonimizar. `AuthSessionValidator` revisa la cookie cada 5 minutos.
- **La baja y la desactivación revocan los enlaces mágicos pendientes** en la misma transacción (`UsedAtUtc`): un enlace pedido antes de la baja no revive al reingresar. Se revoca la fila en lugar de ligar el token al `SecurityStamp` porque el token no guarda el sello y así no hace falta migración.
- **Último administrador y concurrencia** (tarea 058): quitar el rol, dar de baja a un admin, desactivar y borrar una cuenta técnica abren la transacción de escritura **antes** de contar. EF Core con SQLite usa `BEGIN IMMEDIATE`, así que dos operaciones simultáneas se serializan y la segunda ve el resultado de la primera; la que pierde devuelve `LastAdmin`.
- Un socio de baja o anonimizado no puede entrar. Una cuenta técnica desactivada tampoco.

## Ajustes y RGPD
- `Settings/Association` y `Settings/Privacy` se consultan con `SettingsRead` (Presidente y Admin) y solo el Admin los cambia. Los textos de interfaz van en los JSON de i18next (es y ca); los del servidor (emails y aviso por defecto) en `.resx`.
- Roles (`/settings/roles`) muestra socios con cargos y, en una sección aparte, las cuentas técnicas con su último acceso, alta y activar/desactivar/borrar.
- RGPD (`Infrastructure/Members/MemberAnonymizer.cs`): solo exsocios (nunca cuentas técnicas). Por defecto, solo pasada la retención que lista `PrivacyCandidates`; la regla compartida es `MemberRetention.HasElapsed` (baja anterior a «hoy menos los años configurados»; sin plazo, nadie la ha superado).
- **Adelantar la anonimización:** solo si quien anonimiza (cualquier cargo de la Junta, política `Board`) marca «El exsocio ha pedido que se borren sus datos» (derecho de supresión). La ficha avisa y el botón está desactivado hasta marcar la casilla; el servicio lo revalida (`MemberAnonymizationError.RetentionNotElapsed`) porque el POST se puede manipular. El historial queda como `AnonymizedAtRequest`, sin datos personales.
- **Qué borra:** ficha (nombre, email, teléfono, DNI, notas, cotitular, alias, motivo de baja), roles, alias de pagador, enlaces mágicos pendientes, historial propio y los emails de la outbox del socio (por `OutboxMessage.MemberId`, que `EfEmailQueue` rellena al encolar; también por la dirección actual, para filas antiguas). Reescribe la descripción de sus apuntes de caja, borra las notas de sus pagos y las reglas de categoría cuya clave normalizada es su nombre, su alias o un alias de pagador.
- **Qué conserva:** cuotas, pagos, importes, movimientos del banco y apuntes, con «Exsocio nº X»; el texto original del banco (`Movement`/`Details`) no se toca (es el justificante de la entidad). Una ficha anonimizada no se edita, ni se da de baja, ni se readmite.
- **El historial no guarda nombres de personas:** quien anonimizó va en `ByMemberId` y la ficha muestra el nombre sacado de esa ficha (o «Exsocio nº X» si también se anonimizó). Al anonimizar a un administrador se limpian las apariciones antiguas que quedaran en el `Details` de historiales ajenos.
- La anonimización exige escribir el número de socio. Las cuentas técnicas no se anonimizan.

## Servicios de ajustes, roles y privacidad (tarea 214)
- La API de ajustes y las pantallas de React no usan `AsociaDbContext`: interfaz en `Core/Settings` e implementación en `Infrastructure/Settings`.
- `IAssociationSettingsService`: `GetAsync` devuelve los ajustes y las zonas horarias (Europe/Madrid siempre la primera) y `SaveAsync` valida, guarda y escribe el logo en `<DataPath>/uploads` (borra el anterior). Los errores salen como `AssociationSettingsException` con `AssociationSettingsErrorCode`; la página los traduce a los textos que ya existían.
- `IPrivacySettingsService`: `GetAsync` (plazo, aviso y candidatos, con los que tienen cuotas pendientes marcados), `GetCandidateCountAsync` (contador del menú; null si el plazo está desactivado), `SaveNoticeAsync`, `AnonymizeAsync` y `AnonymizeAllAsync`. La confirmación escrita se revalida en el servicio y `ConfirmationMismatch` trae `Expected` para componer el mensaje; la anonimización sigue delegándose en `IMemberAnonymizer`, sin cambios.
- `IRoleAssignmentService` se amplía con `ListRoleHoldersAsync` (misma búsqueda que la página: nombre, email o número; sin búsqueda, solo socios con cargo) y `ListSystemAccountsAsync`. `SetRolesAsync` devuelve `SystemAccountOnlyAdmin` si el destino es una cuenta técnica y no se le deja solo Admin, así que esa regla ya no vive en la página.
- `ISystemAccountManagementService` adapta el `SystemAccountService` estático de Members para que la página no reciba el `DbContext`; los códigos siguen siendo `SystemAccountError`.
- La lista de candidatos y el anonimizador comparten `MemberRetention`; `Members/MemberAnonymizationRetentionTests` compara las dos reglas con el servicio.
- El aviso público vive en `GET /api/v1/privacy-notice` (anónimo) y `src/features/privacy/`; el texto por defecto sale del `.resx` en el idioma de la query.

## API de socios (tarea 220)
- `/api/v1/members` en `Api/Members/MembersEndpoints.cs`, registrado desde `MapMembers()`. Reutiliza los servicios de la tarea 210 sin ampliarlos.
- Lecturas: lista (`?search&status&page&pageSize`; status `active|left|all|never|noemail`), exportación CSV, CSV de ejemplo, ficha, historial y los formularios (alta, edición, baja, reingreso). Acciones: alta, edición, baja y corrección, reingreso, invitar a uno o a los que no han entrado nunca, convertir en cuenta técnica y anonimizar. La importación CSV va en dos pasos con el preview en `IMemoryCache` (10 min), igual que la página. El CSV admite 2 MiB de fichero; la petición entera se corta en 3 MiB antes de leerla y responde 413 `request.too_large`.
- Permisos de la tarea 243 (matriz de `docs/roles.md`): lista, ficha e historial `Board`; exportar `Secretary`; CSV de ejemplo e importación (`import-sample`, `imports/preview`, `imports/{token}/commit`) `Admin`; altas, ediciones, bajas, correcciones y reingresos e invitaciones `Secretary`; convertir en cuenta técnica `Admin`; anonimizar `Board`; cambiar solo el email (`PUT /members/{id}/email`) `Board`, pero con 403 `auth.forbidden` si el socio no tiene cargo y quien llama no es Secretario ni Admin. El email de un cargo en la edición normal también lo decide el servicio con `ActorIsBoard` y `ByMemberId`, que salen de los claims y nunca del cuerpo.
- La ficha (`GET /members/{id}`) devuelve `hasBoardRole`: si la persona tiene algún rol de Treasurer, Secretary, President o Admin. React lo usa para enseñar «Cambiar email». Una ficha anonimizada no se puede editar.
- Las cuentas técnicas no aparecen en ningún endpoint de `{id}`: siempre 404 `members.not_found`.
- Errores de campo: `validation.failed` con `errors` en camelCase y códigos en snake_case (`required`, `email_taken`, `email_requires_board`…). Una única regla de estado sale como código propio: `members.already_left`, `members.already_active`, `members.anonymized`, `members.already_exists`, `members.invalid_headers` y `members.empty_file`. La anonimización sigue pidiendo el número de socio en `confirmation` y responde `members.confirmation_mismatch` si no coincide.
- Otros códigos: `members.not_found` (404; incluye cuentas técnicas), `members.last_active_admin` (409), `members.confirmation_mismatch` (400), `members.retention_not_elapsed`, `members.not_left`, `members.already_anonymized`, `members.admin_not_active`, `members.not_admin`, `members.member_has_data`, `members.system_account_error` e `members.import_expired` (409).
- **Multipart:** el binding de `IFormFile` añade el requisito automático de `UseAntiforgery`, que la base de la API no monta. El preview lo quita con `DisableAntiforgery()` y el CSRF lo sigue validando `ApiAntiforgeryFilter` del grupo (hay test de que sin `X-XSRF-TOKEN` da `csrf.invalid`).
- `MemberInvitationService` vive en `src/Asocia.Web/Members`; la API y React lo usan a través de `IMemberInvitationService`.
- Tests: `FullyQualifiedName~Api.Members`.

## Mis datos (tarea 246)
- `GET /api/v1/me/profile` y `GET /api/v1/me/export` en `Api/Members/MeDataEndpoints.cs`, política `Member`. El id sale **siempre** de `ICurrentMember`: no hay ninguna ruta con el id de otra persona.
- La lógica está en `IMemberDataExportService` (`Core/Members/IMemberDataExportService.cs` + `Infrastructure/Members/MemberDataExportService.cs`). No filtra por `OnlyRealMembers`: una cuenta técnica también tiene derecho a sus datos y devuelve `memberNumber` null.
- El export es un JSON descargado (`Content-Disposition: attachment`, `mis-datos-<fecha>.json`) con la ficha, las cuotas con sus pagos (estado calculado con `FeeChargeStatusCalculator`), el historial y los emails de la outbox. **Sin datos de otras personas:** del historial solo van los roles de quien hizo el cambio (`byRoles`), nunca nombre ni id; de los pagos no van `RecordedByMemberId` ni la transacción; los emails van sin cuerpo.
- Los emails se buscan por `OutboxMessage.MemberId` y, para filas antiguas, por la dirección actual del socio.
- El perfil incluye `associationContactEmail` (de los ajustes), porque `/settings/public` no expone datos de contacto a propósito y la nota de corrección lo necesita.

## API de ajustes, roles, privacidad y emails (tarea 222)
- Endpoints en `Api/Settings/` (ajustes, roles y privacidad) y `Api/Email/EmailOutboxEndpoints.cs` (cola). DTOs como `record`; ningún endpoint usa `AsociaDbContext`. `MapSettingsAdminApi()` se llama desde `SettingsModule.MapSettings()` y `MapEmailOutboxApi()` desde `EmailModule.MapEmail()`: **el `/settings/public` de la tarea 200 sigue registrado en `ApiModule`** para no tocar la base común, y no se duplica.
- Rutas: `GET/PUT /api/v1/settings`, `GET /api/v1/settings/logo` (anónimo), `PUT /api/v1/settings/logo` (multipart, campo `logo`, PNG/JPEG/SVG de 1 MB), `GET /api/v1/roles?query=`, `PUT /api/v1/roles/{memberId}`, `POST /api/v1/roles/system-accounts` (+ `/{id}/activate`, `/{id}/deactivate`, `DELETE /{id}`), `GET /api/v1/privacy`, `GET /api/v1/privacy/candidate-count`, `PUT /api/v1/privacy/notice`, `POST /api/v1/privacy/candidates/{id}/anonymize`, `POST /api/v1/privacy/anonymize-all`, `GET /api/v1/email/outbox` y `POST /api/v1/email/outbox/retry`. Las lecturas `GET /settings`, `GET /roles`, `GET /privacy` y `GET /privacy/candidate-count` exigen `Policies.SettingsRead` (Presidente y Admin); los cambios, la cola de emails y su reintento, `Policies.Admin`. El logo público y `/settings/public` siguen anónimos.
- **Códigos de error** (`settings.`): `name_required`, `name_too_long`, `short_name_too_long`, `tax_id_too_long`, `contact_email_too_long`, `contact_email_invalid`, `culture_invalid`, `time_zone_invalid`, `anonymize_after_years_invalid`, `logo_too_big`, `logo_invalid_type`, `member_not_found`, `last_admin`, `system_account_only_admin`, `system_account_not_found`, `not_system_account`, `email_taken`, `own_account`, `system_account_has_data`, `not_admin`, `already_system_account`, `member_has_data`, `confirmation_mismatch`, `privacy_notice_too_long`, `member_not_left`, `member_already_anonymized`, `anonymization_admin_invalid`, `not_a_member` y `retention_not_elapsed`.
- `SettingsExceptionTranslator` traduce `AssociationSettingsException`, `PrivacySettingsException`, `MemberAnonymizationException` y `KeyNotFoundException` (404 `settings.member_not_found`); no se han cambiado las excepciones. En `confirmation_mismatch` el `detail` lleva el valor que había que escribir (número de socio o cantidad), porque es un dato plano y React compone el aviso.
- **Subida del logo:** el endpoint lee `Request.ReadFormAsync` a mano en lugar de usar `[FromForm]`, porque el binder de Minimal APIs añade metadata de antiforgery que exige `app.UseAntiforgery()` y la app no lo monta (el CSRF lo valida el filtro del grupo). La petición entera se corta en 2 MiB antes de leerla (413 `request.too_large`); el fichero tiene 1 MiB. La validación de tamaño y firma es la de `AssociationLogo`, la misma que la página.
- `GET /api/v1/settings/logo` y `/settings/logo` comparten `AssociationLogoEndpoint.GetAsync`: mismo tipo de contenido, ETag, 304, caché y CSP del SVG.
- Ampliaciones de servicio: `IAssociationSettingsService.SaveLogoAsync` (conserva el resto de ajustes y reutiliza `SaveAsync`) e `ISystemAccountManagementService.CreateAccountAsync` (devuelve `SystemAccountCreation` con el id para el 201; `CreateAsync` sigue igual para la página).

## Emails (outbox)
- Desde la tarea 242b todos los enlaces de email apuntan a la app: el enlace mágico a `/app/auth/verify?token=…`, la invitación a `/app/login?email=…` y el aviso de privacidad a `/app/privacy`. No quedan rutas `/Auth/*` ni `/Privacy`.
- `IEmailQueue` guarda en `OutboxMessages`; `OutboxProcessor` envía por SMTP con límite diario. Los enlaces mágicos van con prioridad High; las invitaciones y avisos, Normal.
- `IOutboxService` (`Infrastructure/Email/OutboxService.cs`): `GetStatsAsync` (delega en `OutboxProcessor`), `ListFailedAsync` (máximo 100 por defecto y nunca el cuerpo) y `RetryFailedAsync` (devuelve los fallidos a Pending y avisa al despachador). La pantalla `/settings/email` usa la API.
- **Diagnóstico sin datos personales:** `OutboxMessage.LastError` guarda un código estable de `OutboxErrorCodes` (`smtp.rejected`, `smtp.timeout`, `smtp.auth_failed`, `smtp.unknown` o `email.body_unreadable`), nunca el texto del servidor SMTP ni el email. Los logs de `OutboxProcessor` usan `{OutboxId}` y no registran la excepción. React traduce el código con `errors.smtp.*` (y `errors.email.body_unreadable`) de `common.json`; si el código es desconocido, enseña el código tal cual.
- El cuerpo se guarda cifrado con Data Protection (`EmailBodyProtection`). `OutboxMessage.MemberId` liga el mensaje a la ficha al encolarlo (búsqueda por email en `EfEmailQueue`), así que al anonimizar se borran también los dirigidos a una dirección que el socio ya había cambiado. La migración `OutboxMemberLink` añadió esa columna con FK `SetNull`.
- Las invitaciones no llevan token: solo avisan y enlazan a `/app/login?email=…`; el aviso de privacidad del email apunta a `/app/privacy`.

## Auditoría, exportación mínima e invitación (tarea 247)
- `AuditEntry` (`Core/Audit`) guarda `OccurredAtUtc`, `ActorMemberId` (FK `SetNull`: borrar una cuenta no rompe el registro), `ActorRoles`, `Action`, `TargetType`, `TargetId` y `Details`. La migración es `AddAuditLog`. El instante sale de `TimeProvider`; nunca se guarda el cuerpo de la petición.
- `IAuditLog` (`Infrastructure/Audit/AuditLogService.cs`) registra y pagina de lo más reciente a lo más antiguo, resolviendo el nombre del actor al leer.
- **Códigos** en `AuditActions`: `members.export`, `members.anonymize`, `members.change_email` y `admin.action`. `admin.action` usa `TargetType` con la plantilla de ruta (`/members/{id}/email`, sin `/api/v1`), `TargetId` con el valor de `id`/`memberId` y `Details` con el método HTTP.
- **Escrituras del Admin:** `AdminAuditMiddleware` (`src/Asocia.Web/Audit/`) registra en un solo sitio todo método no GET de `/api/v1` hecho por una sesión con rol Admin y con respuesta < 400. Los GET no se registran y las peticiones rechazadas (403, CSRF, validación) tampoco. Va después de autorización.
- **Exportar** registra siempre (`GET /members/export`, Secretario o Admin) y el CSV es mínimo: `MemberNumber;FirstName;LastName;Email;Phone;JoinedOn;Status`, con `active`/`left`. No lleva DNI, alias, cotitular ni notas; el CSV de ejemplo de importación sigue usando el export completo. React pide confirmación con el aviso de datos personales antes de descargar.
- **Cambiar el email de una persona con cargo** registra `members.change_email` tanto por `PUT /members/{id}/email` como por la edición completa (`PUT /members/{id}`). Además, `MemberRegistryService.UpdateAsync` encola un aviso al email antiguo (categoría `email-change`, textos `EmailChange_*` de `MembersText` y su `.ca`), en el idioma del socio.
- La ficha (`GET /members/{id}`) devuelve `invitationStatus` (`none`, `pending`, `sent` o `failed`) y `invitationStatusAtUtc` del último email de categoría `invitation` de la outbox, ligado por `MemberId` o por la dirección actual. No enseña la cola.
- `GET /api/v1/audit` exige `SettingsRead` (Presidente y Admin), pagina con `?page&pageSize` y la pantalla es Configuración → Registro. Solo lectura.
- Filtro de tests: `FullyQualifiedName~Audit|FullyQualifiedName~Members|FullyQualifiedName~Settings`; en React, `MembersListPage`, `MemberDetailsPage` y `SettingsPages` (incluye `AuditPage.cases.tsx`).

## Trampas conocidas
- El historial guarda **nombres de campos**, no valores. Una ficha con historial anterior a la tarea 055 puede tener entradas con `BirthDate` o `Address`: se muestran tal cual y no rompen la página; no hay que tocarlas.
- **Fechas del historial** (tarea 056): `LeaveUpdated` y `Rejoined` guardan la fecha en ISO (`yyyy-MM-dd`) dentro de `Details`. No se cambia lo guardado: al mostrar, `HistoryText.FormatDates` cambia cada fecha ISO completa por `DateText.Format`. Una fecha imposible o un número que no es una fecha se dejan igual. Lo hace así porque el historial ya escrito no se puede reescribir sin tocarlo a mano.
- Cambiar el email sin renovar `SecurityStamp` deja la sesión vieja viva. El servicio ya lo hace en la misma transacción.
- El contador «No han entrado nunca» y la invitación masiva deben usar el mismo filtro (`OnlyRealMembers`), o invitan a cuentas técnicas que no salen en la lista.
- `MemberNumber` nullable: no lo imprimas con `.ToString()` directo ni lo asignes a `int`; usa `?.ToString()` o `?? 0` según el contexto.
- Las cuentas técnicas no pueden tener cuotas: `RecurringFeeService` lanza `InvalidOperationException` y `FeeChargeService` las excluye. Si aparece una cuota suya, es un dato mal puesto.
- Al filtrar `db.Members` en una consulta nueva, pregúntate si debe incluir cuentas técnicas. Por defecto, no.

## Tests útiles
- Filtro: `FullyQualifiedName~Members|FullyQualifiedName~Auth|FullyQualifiedName~Settings|FullyQualifiedName~Persistence|FullyQualifiedName~Shared`.
- `Members/SystemAccountTests.cs` cubre arranque, login, listas, cuotas, emparejador, roles, borrado, conversión e importación.
- Tarea 058: `Members/RoleHolderEmailPermissionTests`, `Members/SystemAccountAccessTests`, `Auth/MagicLinkRevocationTests` y `Settings/LastAdminConcurrencyTests` (dos `DbContext` sobre el mismo fichero y una barrera en la primera lectura de `MemberRoles`).
- Tarea 243 (matriz de permisos): `Api/Members/MembersAuthorizationTests`, `Api/Settings/SettingsPermissionsTests` y los `*ApiAuthorizationTests` de `Api/Fees`, `Api/Banking` y `Api/Ledger`. Los `GET` de tesorería se prueban con Secretario y Presidente; las escrituras, con los dos excluidos.
- `Persistence/MigrationChainTests.cs` comprueba que una base antigua migra sin perder número ni convertir socios en cuentas técnicas, y que quitar `BirthDate` y `Address` conserva el resto de la ficha.
- `Members/RemovedMemberFieldsTests.cs` impide que vuelvan `BirthDate` o `Address` al código y a los textos (salvo Migrations y las direcciones de email).
- Si añades una migración, solo una tarea a la vez; nunca edites una publicada y no uses nombres fijos en la cadena de migraciones.
- Los helpers de `tests/*/Support` son un contrato compartido: si el administrador de prueba se crea como socio, adáptate en tus tests en lugar de cambiar Support.
