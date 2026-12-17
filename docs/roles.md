# Roles, permisos y flujos de trabajo

Este documento explica **quién puede hacer qué** en Asocia y **cómo se trabaja** con cada rol. Va dirigido a la Junta y al administrador de cada instalación. Las notas técnicas están en [agentes/socios-plataforma.md](agentes/socios-plataforma.md).

> Refleja la matriz de roles acordada el 2026-12-03 para la interfaz de React (fase 1 y parte de la fase 2). Las funciones que aún no existen están en [Lo que todavía no existe](#lo-que-todavía-no-existe).

## Los roles

| Rol | Quién es | Para qué sirve |
|---|---|---|
| **Socio** | Cualquier socio activo con email | Ver sus cuotas y sus datos |
| **Tesorero** | Cargo de Junta | Llevar el dinero: banco, cuotas, caja e informes |
| **Secretario** | Cargo de Junta | Llevar el registro de socios: altas, bajas, datos e invitaciones. Consulta la tesorería |
| **Presidente** | Cargo de Junta | Supervisar: consulta la tesorería, los socios y la configuración, sin operar |
| **Administrador** | Una persona de confianza, socia o no | Configurar la instalación. También puede hacer todo lo de los demás roles, para suplir a un cargo que no puede actuar |

Se aplica el **mínimo privilegio**: cada cargo opera solo en lo suyo y consulta lo que necesita para supervisar.

**Cómo se combinan los roles:**
- El rol **Socio no se asigna**: lo tiene cualquier socio activo que tenga email.
- Los otros cuatro los asigna el **administrador** en **Configuración → Roles**, y una persona puede tener varios. Por ejemplo, un secretario que también es administrador.
- **Cuentas técnicas:** el administrador no tiene por qué ser socio. Una cuenta técnica es un usuario que no es socio: no tiene número de socio ni cuota, no sale en las listas de socios y solo puede tener el rol Administrador.
- **Pocos administradores.** Todo lo que hace un administrador queda registrado, y ese registro lo consultan el presidente y el administrador. Si el administrador es alguien de fuera de la asociación, hace falta un acuerdo de encargado del tratamiento (RGPD).
- **Último administrador:** la aplicación no deja quitar el rol al último administrador activo.
- **Los cambios se aplican enseguida:** si a alguien se le cambian los roles, o se le da de baja, o se le cambia el email, su sesión abierta se cierra en unos minutos como máximo.

## Qué puede hacer cada rol

✅ = puede · 👁 = solo consulta · — = no tiene acceso

### Lo propio de cada socio

| Acción | Socio | Tesorero | Secretario | Presidente | Admin |
|---|:-:|:-:|:-:|:-:|:-:|
| Ver sus cuotas pagadas y pendientes (**Mis cuotas**) | ✅ | ✅ | ✅ | ✅ | ✅ |
| Ver sus datos y descargarlos (**Mis datos**, RGPD) | ✅ | ✅ | ✅ | ✅ | ✅ |

### Socios

| Acción | Socio | Tesorero | Secretario | Presidente | Admin |
|---|:-:|:-:|:-:|:-:|:-:|
| Ver la lista de socios, su ficha y si están al corriente de pago | — | 👁 | ✅ | 👁 | ✅ |
| Dar de alta y editar socios | — | — | ✅ | — | ✅ |
| Dar de baja, cambiar la fecha de baja y reingresar | — | — | ✅ | — | ✅ |
| Invitar a entrar en la web | — | — | ✅ | — | ✅ |
| Exportar la lista de socios (CSV) | — | — | ✅ | — | ✅ |
| Cambiar el email de una persona con cargo | — | ✅ | ✅ | ✅ | ✅ |
| Anonimizar a un exsocio (RGPD) | — | ✅ | ✅ | ✅ | ✅ |
| Importar socios (CSV, puesta en marcha) | — | — | — | — | ✅ |
| Convertir un socio en cuenta técnica | — | — | — | — | ✅ |
| Ver el capital social de un socio (solo cooperativas) | 👁 (el suyo) | 👁 | 👁 | 👁 | ✅ |
| Apuntar, corregir y borrar movimientos de capital social (solo cooperativas) | — | ✅ | — | — | ✅ |

- **Exportar** saca solo los campos necesarios, avisa al descargar de que el fichero tiene datos personales y deja registrado quién exportó y cuándo.
- **Cambiar el email de una persona con cargo:** el email es la llave del login. Lo puede cambiar cualquier cargo de la Junta (por ejemplo, si el tesorero ha perdido el acceso a su correo). Se avisa al email antiguo y el historial guarda quién lo cambió.
- **Anonimizar** pide confirmar escribiendo el número de socio.
- **Importar** es una herramienta para poner en marcha una asociación nueva; no está en el menú de la Junta.
- **Capital social:** solo existe si la entidad es una **cooperativa** (se elige en Configuración → Asociación). Cada socio tiene sus aportaciones y devoluciones; el saldo no puede quedar negativo. Lo apunta el tesorero y el socio ve lo suyo en **Mis datos**.

### Tesorería

| Acción | Socio | Tesorero | Secretario | Presidente | Admin |
|---|:-:|:-:|:-:|:-:|:-:|
| Ver movimientos del banco, importaciones y cuentas bancarias | — | ✅ | 👁 | 👁 | ✅ |
| Importar extractos del banco | — | ✅ | — | — | ✅ |
| Revisar ingresos (emparejar un pago con un socio y una cuota) | — | ✅ | 👁 | 👁 | ✅ |
| Clasificar gastos e ingresos que no son cuotas, y gestionar sus categorías y reglas | — | ✅ | 👁 | 👁 | ✅ |
| Caja (efectivo) y cuentas de caja | — | ✅ | 👁 | 👁 | ✅ |
| Tipos de cuota, cuotas y pagos a mano | — | ✅ | 👁 | 👁 | ✅ |
| Quién debe qué | — | ✅ | 👁 | 👁 | ✅ |
| Estado de cuentas (informe) | — | ✅ | 👁 | 👁 | ✅ |

### Configuración

| Acción | Socio | Tesorero | Secretario | Presidente | Admin |
|---|:-:|:-:|:-:|:-:|:-:|
| Datos de la asociación (nombre, NIF, email de contacto, logo, idioma…) | — | — | — | 👁 | ✅ |
| Tipo de entidad (asociación o cooperativa) | — | — | — | 👁 | ✅ |
| Roles: ver quién tiene cada uno | — | — | — | 👁 | ✅ |
| Roles: asignarlos y gestionar cuentas técnicas | — | — | — | — | ✅ |
| Privacidad: texto del aviso y años de conservación | — | — | — | 👁 | ✅ |
| Cola de emails (ver y reintentar) | — | — | — | — | ✅ |
| Registro de acciones del administrador | — | — | — | 👁 | 👁 |

La Junta no ve la cola de emails, pero sí el estado del envío donde le importa: en la ficha del socio, «invitación enviada» o «no se pudo enviar».

**Páginas públicas, sin entrar:** el aviso de privacidad y la página para pedir el enlace de acceso.

**Algunas reglas que no se pueden saltar, ni siquiera el administrador:**
- Los movimientos del banco no se pueden borrar desde la web. Lo que sí se puede es deshacer un emparejamiento.
- Un socio con historial no se borra: se le da de baja. Pasados los años de conservación, se le puede anonimizar. Antes de ese plazo solo se puede si el exsocio ha pedido que se borren sus datos (derecho de supresión) y se marca expresamente.
- Una ficha anonimizada ya no se puede editar, dar de baja ni reingresar.
- Una cuenta técnica no se da de baja ni se reingresa desde Socios: se desactiva y se activa en Configuración → Roles.

## El menú y la página de Inicio

**Menú:** una columna lateral plegable a la izquierda (estilo Claude/ChatGPT, decidido el 2026-12-04, tarea 251), con la **misma estructura para todos los roles**: cambian solo las entradas que salen. Inicio y **Mi área** (Mis cuotas y Mis datos), para todos. Debajo, según el rol: **Socios**, **Tesorería** (Cuotas, con los tipos dentro; Banco; Caja) y **Configuración**. La sección abierta enseña sus subpáginas, cada una con el permiso de su ruta. Abajo, el usuario, con Mis datos, el idioma y Salir. En el móvil, la columna sale como panel desde la izquierda y hay una barra abajo con los 3-5 accesos más usados del rol. Quien solo consulta ve las mismas pantallas, sin los botones de operar.

**Inicio según el rol** (quien tiene varios roles ve todos sus bloques):
- **Socio:** sus cuotas y un enlace a Mis datos.
- **Tesorero:** solo dinero: ingresos por revisar, movimientos sin clasificar, cuotas vencidas sin pagar y la fecha de la última importación, con los botones Importar y Revisar.
- **Secretario:** socios (altas y bajas recientes, socios sin email, invitaciones que no se pudieron enviar, exsocios pendientes de anonimizar) y un resumen de tesorería de solo lectura.
- **Presidente:** solo cifras (saldos y pendiente de cobro) y el enlace al Estado de cuentas.
- **Administrador:** todo lo anterior, más los emails fallidos y pendientes.

## Cómo se entra

1. La persona escribe su email en **Entrar**.
2. Si el email es de un socio activo o de una cuenta técnica activa, recibe un enlace que sirve **una sola vez** y caduca en **15 minutos**.
3. Abre el enlace y ya está dentro. La sesión dura semanas en ese dispositivo.

No hay contraseñas. Un exsocio, una ficha anonimizada o una cuenta técnica desactivada no pueden entrar. Se pueden pedir 3 enlaces cada 15 minutos como máximo.

## Flujos de trabajo

### Administrador: poner en marcha la instalación

1. **Primer acceso.** El email de administrador inicial se pone en la configuración del servidor (`.env`). Al arrancar, la aplicación crea con él una cuenta técnica de administrador, o, si ese email ya es de un socio, le da el rol. Ver [despliegue.md](despliegue.md).
2. **Configuración → Asociación:** nombre, nombre corto, NIF, email de contacto, logo, idioma por defecto, zona horaria y **tipo de entidad**. Si es una cooperativa, se activa el capital social de los socios; si es una asociación, esa parte no aparece. El email de contacto es el que sale en el aviso de privacidad.
3. **Configuración → Roles:** asignar presidente, tesorero y secretario. Si hace falta, crear más cuentas técnicas.
4. **Socios → Importar** (solo administrador): si la asociación ya tenía una lista de socios, se sube un CSV. La aplicación enseña una vista previa con los errores antes de guardar nada.
5. **Configuración → Privacidad:** revisar el texto del aviso de privacidad y los años que se conservan los datos de los exsocios.
6. Comprobar en **Configuración → Emails** que los envíos salen.

**De vez en cuando:**
- Si un cargo no puede actuar (ha perdido el email, no tiene ordenador…), el administrador puede hacerlo en su lugar. Queda registrado.
- Si el exsocio pide que se borren sus datos antes de que acabe el plazo, se hace desde su ficha marcando **«El exsocio ha pedido que se borren sus datos»**. Sin esa marca, la aplicación no deja adelantar la anonimización, y el historial deja constancia de que fue a petición suya.
- Cuando cambia la Junta, actualizar los roles y quitarle el rol a quien deje el cargo.

### Secretario: llevar el registro de socios

- **Carga inicial:** la hace el administrador al poner en marcha la instalación (Socios → Importar).
- **Alta de un socio nuevo:** Socios → Nuevo socio. El email es obligatorio, porque es con lo que el socio entra en la web.
- **Invitar:** desde la lista de socios se puede invitar de una vez a todos los que no han entrado nunca, o a uno desde su ficha. La invitación es un email que explica cómo entrar.
- **Cambios de datos:** desde la ficha, con **Editar**. Cada cambio queda en el historial del socio. El historial guarda qué campo cambió, no el valor que tenía. Si cambia el email de alguien con cargo, se avisa al email antiguo.
- **Baja:**
  1. Desde la ficha, **Dar de baja**, con la fecha de baja.
  2. Desde ese momento, el socio ya no puede entrar y no se le generan más cuotas. También pierde sus roles (tesorero, secretario…), y queda anotado en el historial.
  3. Si la fecha estaba mal, se corrige con **Cambiar baja**.
- **Reingreso:** desde la ficha de un exsocio, **Reingresar**. Vuelve como socio sin roles: si recupera un cargo, el administrador se lo asigna de nuevo en Configuración → Roles.
- **Exportar:** desde la lista de socios. El fichero tiene datos personales: se guarda solo donde haga falta y se borra después. Queda registrado quién exportó y cuándo.
- **Anonimizar:** revisar de vez en cuando los exsocios que ya han pasado el plazo de conservación y anonimizarlos desde su ficha, escribiendo su número de socio para confirmarlo. Si el exsocio pide que se borren sus datos antes, se marca **«El exsocio ha pedido que se borren sus datos»**. El tesorero y el presidente también pueden hacerlo.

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

En **Inicio**, el tesorero ve lo pendiente: ingresos por revisar, movimientos sin clasificar, cuotas vencidas sin pagar y la fecha de la última importación.

### Presidente: supervisar

- Consulta la tesorería (movimientos, caja, cuotas, **Quién debe qué** y **Estado de cuentas**), la lista de socios y la configuración, pero no opera: no importa, no empareja, no clasifica, no cobra ni da de alta.
- Puede cambiar el email de una persona con cargo y anonimizar exsocios.
- Consulta el registro de acciones del administrador.
- En **Inicio** ve las cifras: saldos y pendiente de cobro.

### Socio

- Entra con su email y ve **Mis cuotas** (pagadas y pendientes) y **Mis datos**, que puede descargar.
- Puede leer el aviso de privacidad en todo momento. Para corregir datos o ejercer otros derechos, escribe al email de contacto de la asociación, que aparece en ese aviso.

## Lo que todavía no existe

Está previsto en las fases siguientes (ver la sección 3a de [AGENTS.md](../AGENTS.md)):
- **Documentos del socio** (fase 3): estatutos, reglamento y otros documentos con control de quién ve qué.
- **Junta, cargos y mandatos** (fase 3): con fechas de inicio y fin. Hoy los cargos son solo roles de permiso.
- **Vicepresidente y vocales:** no tienen rol propio todavía.
- **Facturas y justificantes** (fase 2): con el PDF adjunto y la aprobación del presidente.
- **Informes anuales** (fase 2): balance, liquidación y presupuesto para la asamblea.
- **Asambleas y reuniones de Junta** (fase 4): convocatorias, actas, asistencia y delegaciones.
