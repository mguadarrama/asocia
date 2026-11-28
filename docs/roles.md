# Roles, permisos y flujos de trabajo

Este documento explica **quién puede hacer qué** en Asocia y **cómo se trabaja** con cada rol. Va dirigido a la Junta y al administrador de cada instalación. Las notas técnicas están en [agentes/socios-plataforma.md](agentes/socios-plataforma.md).

> Refleja la aplicación al final de la fase 1 y de parte de la fase 2. Las funciones que aún no existen están en [Lo que todavía no existe](#lo-que-todavía-no-existe).

## Los roles

| Rol | Quién es | Para qué sirve |
|---|---|---|
| **Socio** | Cualquier socio activo con email | Entrar en la web. Todavía no ve sus datos (llega en la fase 3) |
| **Tesorero** | Cargo de Junta | Llevar el dinero: banco, cuotas, caja e informes |
| **Secretario** | Cargo de Junta | Llevar el registro de socios: altas, bajas, datos e invitaciones |
| **Presidente** | Cargo de Junta | Puede hacer todo lo del tesorero y del secretario, sobre todo para supervisar y para suplirlos |
| **Administrador** | Una persona de confianza, socia o no | Configurar la instalación: ajustes, permisos, privacidad y emails. También puede hacer todo lo de los demás roles |

**Cómo se combinan los roles:**
- El rol **Socio no se asigna**: lo tiene cualquier socio activo que tenga email.
- Los otros cuatro se asignan en **Ajustes → Roles**, y una persona puede tener varios. Por ejemplo, un secretario que también es administrador.
- **Cuentas técnicas:** el administrador no tiene por qué ser socio. Una cuenta técnica es un usuario que no es socio: no tiene número de socio ni cuota, no sale en las listas de socios y solo puede tener el rol Administrador. Sirve, por ejemplo, para que una persona de fuera de la asociación, o un email aparte, mantenga la instalación.
- **Último administrador:** la aplicación no deja quitar el rol al último administrador activo, para que la instalación nunca se quede sin nadie que la pueda configurar.
- **Los cambios se aplican enseguida:** si a alguien se le cambian los roles, o se le da de baja, o se le cambia el email, su sesión abierta se cierra en unos minutos como máximo.

## Qué puede hacer cada rol

✅ = puede · 👁 = solo consulta · — = no tiene acceso

### Socios

| Acción | Socio | Tesorero | Secretario | Presidente | Admin |
|---|:-:|:-:|:-:|:-:|:-:|
| Ver la lista de socios y su ficha | — | 👁 | ✅ | ✅ | ✅ |
| Dar de alta, editar e importar socios (CSV) | — | — | ✅ | ✅ | ✅ |
| Dar de baja, cambiar la fecha de baja y reingresar | — | — | ✅ | ✅ | ✅ |
| Exportar la lista de socios (CSV) | — | — | ✅ | ✅ | ✅ |
| Invitar a entrar en la web (a uno o a todos los que no han entrado nunca) | — | — | ✅ | ✅ | ✅ |
| Anonimizar a un exsocio (RGPD) | — | — | — | — | ✅ |
| Convertir un socio en cuenta técnica | — | — | — | — | ✅ |

**El correo de una persona con cargo** (tesorero, secretario, presidente o administrador) solo lo puede cambiar un administrador: el correo es la llave del login y, si no, un secretario podría quedarse con esa cuenta. El secretario puede cambiar el resto de sus datos y el correo de los socios sin cargo.

### Tesorería

| Acción | Socio | Tesorero | Secretario | Presidente | Admin |
|---|:-:|:-:|:-:|:-:|:-:|
| Importar extractos del banco y ver los movimientos | — | ✅ | — | ✅ | ✅ |
| Revisar ingresos (emparejar un pago con un socio y una cuota) | — | ✅ | — | ✅ | ✅ |
| Clasificar gastos e ingresos que no son cuotas, y gestionar sus categorías y reglas | — | ✅ | — | ✅ | ✅ |
| Caja (efectivo) y cuentas de caja | — | ✅ | — | ✅ | ✅ |
| Tipos de cuota, cuotas, pagos a mano y «Quién debe qué» | — | ✅ | — | ✅ | ✅ |
| Cuentas bancarias | — | ✅ | — | ✅ | ✅ |
| Estado de cuentas (informe) | — | ✅ | 👁 | ✅ | ✅ |

### Configuración

| Acción | Socio | Tesorero | Secretario | Presidente | Admin |
|---|:-:|:-:|:-:|:-:|:-:|
| Ajustes de la asociación (nombre, NIF, email de contacto, logo, idioma…) | — | — | — | — | ✅ |
| Asignar roles y gestionar cuentas técnicas | — | — | — | — | ✅ |
| Privacidad: texto del aviso, años de conservación y exsocios que se pueden anonimizar | — | — | — | — | ✅ |
| Cola de emails (ver qué se ha enviado y qué está pendiente) | — | — | — | — | ✅ |

**Páginas públicas, sin entrar:** la portada, el aviso de privacidad y la página para pedir el enlace de acceso.

**Algunas reglas que no se pueden saltar, ni siquiera el administrador:**
- Los movimientos del banco no se pueden borrar desde la web. Lo que sí se puede es deshacer un emparejamiento.
- Un socio con historial no se borra: se le da de baja. Pasados los años de conservación, se le puede anonimizar. Antes de ese plazo solo se puede si el exsocio ha pedido que se borren sus datos (derecho de supresión) y el administrador lo marca expresamente.
- Una ficha anonimizada ya no se puede editar, dar de baja ni reingresar.
- El correo de una persona con cargo solo lo puede cambiar un administrador.
- Una cuenta técnica no se da de baja ni se reingresa desde Socios: se desactiva y se activa en Ajustes → Roles.

## Cómo se entra

1. La persona escribe su email en **Entrar**.
2. Si el email es de un socio activo o de una cuenta técnica activa, recibe un enlace que sirve **una sola vez** y caduca en **15 minutos**.
3. Abre el enlace y ya está dentro. La sesión dura semanas en ese dispositivo.

No hay contraseñas. Un exsocio, una ficha anonimizada o una cuenta técnica desactivada no pueden entrar. Se pueden pedir 3 enlaces cada 15 minutos como máximo.

## Flujos de trabajo

### Administrador: poner en marcha la instalación

1. **Primer acceso.** El email de administrador inicial se pone en la configuración del servidor (`.env`). Al arrancar, la aplicación crea con él una cuenta técnica de administrador, o, si ese email ya es de un socio, le da el rol. Ver [despliegue.md](despliegue.md).
2. **Ajustes → Asociación:** nombre, nombre corto, NIF, email de contacto, logo, idioma por defecto y zona horaria. El email de contacto es el que sale en el aviso de privacidad.
3. **Ajustes → Roles:** asignar presidente, tesorero y secretario. Si hace falta, crear más cuentas técnicas.
4. **Ajustes → Privacidad:** revisar el texto del aviso de privacidad y los años que se conservan los datos de los exsocios.
5. Comprobar en **Emails** que los envíos salen.

**De vez en cuando:**
- Revisar en **Privacidad** los exsocios que ya han pasado el plazo de conservación y anonimizarlos desde su ficha. Para confirmarlo, hay que escribir su número de socio.
- Si el exsocio pide que se borren sus datos antes de que acabe el plazo, se hace desde su ficha marcando **«El exsocio ha pedido que se borren sus datos»**. Sin esa marca, la aplicación no deja adelantar la anonimización, y el historial deja constancia de que fue a petición suya.
- Cuando cambia la Junta, actualizar los roles y quitarle el rol a quien deje el cargo.

### Secretario: llevar el registro de socios

- **Carga inicial:** en Socios → Importar, se sube un CSV. La aplicación enseña una vista previa con los errores antes de guardar nada. También se puede descargar un CSV de ejemplo.
- **Alta de un socio nuevo:** Socios → Nuevo socio. El email es obligatorio, porque es con lo que el socio entra en la web.
- **Invitar:** desde la lista de socios se puede invitar de una vez a todos los que no han entrado nunca, o a uno desde su ficha. La invitación es un email que explica cómo entrar.
- **Cambios de datos:** desde la ficha, con **Editar**. Cada cambio queda en el historial del socio. El historial guarda qué campo cambió, no el valor que tenía. El correo de alguien con cargo solo lo puede cambiar un administrador: el secretario lo ve en solo lectura y puede editar el resto.
- **Baja:**
  1. Desde la ficha, **Dar de baja**, con la fecha de baja.
  2. Desde ese momento, el socio ya no puede entrar y no se le generan más cuotas.
  3. Si la fecha estaba mal, se corrige con **Cambiar baja**.
- **Reingreso:** desde la ficha de un exsocio, **Reingresar**.

### Tesorero: el ciclo mensual

1. **Importar el extracto.** Se descarga de CaixaBank el `.xls` de movimientos y se sube en **Importar extracto**. Si se solapa con uno anterior, los movimientos repetidos no se duplican.
2. **Revisar ingresos.** La aplicación propone para cada ingreso de qué socio es y a qué cuota corresponde: mira el nombre del ordenante, el concepto y el importe. El tesorero confirma la propuesta, la corrige o la asigna a mano.
   - Si un socio paga varios meses de golpe, el pago se reparte entre sus cuotas pendientes, empezando por la más antigua.
   - Cuando se confirma, la aplicación aprende el nombre del ordenante para la próxima vez.
   - Un ingreso que no es una cuota se marca como «no es una cuota» y pasa a clasificar.
3. **Clasificar.** Los gastos, y los ingresos que no son cuotas, se asignan a una categoría (agua, luz, mantenimiento…). Las reglas aprendidas proponen la categoría la siguiente vez.
4. **Caja.** Los cobros y pagos en efectivo se apuntan en Caja. Un pago de cuota en efectivo se apunta a nombre del socio, y cuenta como pagado igual que una transferencia.
5. **Quién debe qué.** Muestra las cuotas vencidas que aún tienen algo pendiente, socio por socio.
6. **Estado de cuentas.** Es el informe de ingresos y gastos por categoría. Se puede imprimir para la Junta o la asamblea.

**Cuotas:**
- Las cuotas mensuales se **generan solas** cada mes para los socios activos que tienen un tipo de cuota asignado.
- Una cuota puede tener un importe propio para un socio concreto.
- En **Tipos de cuota** se crean los tipos. Con **Asignar a los socios activos sin cuota**, se asigna un tipo de una vez a todos los socios activos que todavía no tienen ninguno.
- Las cuotas puntuales, como una derrama o una cuota de entrada, se crean a mano en **Cuotas**.

En **Inicio**, el tesorero ve el saldo del banco y de la caja y los avisos pendientes: ingresos por revisar, movimientos por clasificar y socios con deudas.

### Presidente: supervisar y suplir

- Ve todo lo que ven el tesorero y el secretario, y puede hacer lo mismo que ellos. Así, si uno de los dos no está, el presidente puede encargarse.
- Su uso habitual es consultar: **Estado de cuentas**, **Quién debe qué** y la lista de socios.
- No tiene acceso a la configuración (Ajustes, Roles, Privacidad y Emails), salvo que además sea administrador.

### Socio

- Entra con su email. Por ahora, la web le da la bienvenida y nada más.
- Puede leer el aviso de privacidad en todo momento. Para ejercer sus derechos (acceso, rectificación, borrado…), escribe al email de contacto de la asociación, que aparece en ese aviso.

## Lo que todavía no existe

Está previsto en las fases siguientes (ver la sección 3a de [AGENTS.md](../AGENTS.md)):
- **Área del socio** (fase 3): que cada socio vea sus datos y sus cuotas pagadas y pendientes, y pueda exportarlos.
- **Junta, cargos y mandatos** (fase 3): con fechas de inicio y fin. Hoy los cargos son solo roles de permiso.
- **Vicepresidente y vocales:** no tienen rol propio todavía.
- **Facturas y justificantes** (fase 2): con el PDF adjunto y la aprobación del presidente.
- **Informes anuales** (fase 2): balance, liquidación y presupuesto para la asamblea.
- **Asambleas y reuniones de Junta** (fase 4): convocatorias, actas, asistencia y delegaciones.
