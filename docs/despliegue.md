# Despliegue de Asocia

Esta guía explica cómo instalar Asocia en un servidor propio, cómo actualizarla
y cómo recuperar los datos si algo sale mal. Está pensada para la persona que
lleva la informática de la asociación (o para quien le eche una mano): no hace
falta saber Docker, pero sí poder entrar por SSH al servidor.

Asocia es **una instalación por asociación**: la base de datos y los ficheros
viven en el servidor de la asociación, no en una plataforma central. Nadie más
ve esos datos.

---

## 1. Qué se necesita

| Cosa | Detalle |
|---|---|
| **Servidor** | Un VPS pequeño con **Debian 12+** o **Ubuntu 24.04+**, 1 vCPU, **2 GB de RAM** (con 1 GB va, pero justo) y 20 GB de disco. Arquitectura amd64. OVHcloud VPS-1 es una opción de referencia. |
| **Dominio** | Un dominio o subdominio (por ejemplo `asocia.miasociacion.org`) con acceso a su DNS. |
| **Correo saliente (SMTP)** | Una cuenta SMTP. La opción de referencia es **Brevo** (plan gratuito de 300 emails al día, empresa francesa, datos en la UE). También vale el SMTP de Gmail con una contraseña de aplicación o cualquier otro proveedor. |
| **Copias de seguridad** | Un bucket de almacenamiento compatible con S3: **OVH Object Storage**, **Cloudflare R2** o **Backblaze B2**. Cuesta céntimos al mes. |
| **Acceso al servidor** | Usuario con `sudo` y los puertos **22, 80 y 443** abiertos (80 y 443 los necesita Caddy para el HTTPS). |

**Una sola instancia.** La base de datos es SQLite y la app está pensada para
ejecutarse una vez. No arranques dos copias del contenedor `app` sobre el mismo
volumen: se bloquearían.

### Antes de empezar: el DNS

1. Crea un registro **A** que apunte al dominio (o subdominio) a la IP del VPS:

   ```
   asocia.miasociacion.org.   3600   IN   A   203.0.113.10
   ```

2. Comprueba que ya resuelve antes de instalar (Caddy pide el certificado en el
   primer arranque y falla si el DNS todavía no apunta al servidor):

   ```sh
   dig +short asocia.miasociacion.org
   ```

Los registros de correo (SPF, DKIM y DMARC) se explican en la sección 8.

---

## 2. Instalación paso a paso

### 2.1. Entra por SSH

```sh
ssh usuario@203.0.113.10
```

### 2.2. Descarga el instalador de la release

Elige la versión publicada en
`https://github.com/mguadarrama/asocia/releases` y descarga su `install.sh`:

```sh
curl -fsSL -o install.sh \
  https://github.com/mguadarrama/asocia/releases/download/v1.0.0/install.sh
```

### 2.3. Ejecútalo con sudo

```sh
sudo ASOCIA_VERSION=1.0.0 bash install.sh
```

El instalador:

1. comprueba que el sistema es Debian o Ubuntu;
2. instala Docker si no está;
3. crea `/opt/asocia`;
4. descarga `compose.yml`, `Caddyfile`, `litestream.yml` y `.env.example` de la
   release;
5. pregunta los datos y escribe `/opt/asocia/.env` con permisos `600`;
6. hace `docker compose pull` y `docker compose up -d`.

Los datos que pide son:

- **Dominio** (sin `https://`).
- **Idioma por defecto** de la interfaz: `es` o `ca`.
- **Email del administrador inicial**: con ese email se entra la primera vez.
  La app le da el rol de administrador al arrancar.
- **SMTP**: servidor, puerto, usuario y contraseña o clave SMTP; remitente y
  dirección de respuesta.
- **Bucket**: endpoint, región, nombre, carpeta y claves de acceso.

**Es idempotente.** Si `/opt/asocia/.env` ya existe, no lo vuelve a preguntar
ni lo sobrescribe: solo actualiza los ficheros de la release y aplica
`docker compose up -d`. Para cambiar un dato, edita `.env` a mano y ejecuta
`cd /opt/asocia && docker compose up -d`.

### 2.4. Comprueba que arranca

```sh
cd /opt/asocia
docker compose ps
curl -fsS https://asocia.miasociacion.org/health   # tiene que decir Healthy
```

`docker compose ps` tiene que mostrar los tres servicios (`app`, `caddy` y
`litestream`) en marcha. La primera vez, Caddy tarda uno o dos minutos en
obtener el certificado de Let's Encrypt. Si el `curl` falla, mira la sección 10.

### 2.5. Primer acceso

1. Abre `https://asocia.miasociacion.org`.
2. Escribe el email del administrador y pide el enlace de acceso.
3. Abre el enlace del correo (mira también la carpeta de spam). Caduca en unos
   15 minutos y solo vale una vez.
4. En **Ajustes → Asociación**, rellena el nombre, el CIF, el email de contacto,
   la zona horaria y el logo. Estos datos salen en la web y en los emails.
5. En **Ajustes → Roles**, reparte los cargos (tesorero, secretario, presidente)
   entre los socios que ya existan.

En la **portada pública**, el email y el teléfono de contacto no se ven hasta
que la persona pulsa «Mostrar email y teléfono»: así no los recogen los robots
que buscan direcciones para mandar spam. La petición va limitada por IP. El
formulario de contacto llegará en una fase posterior; mientras tanto, el botón
es la única forma de escribir a la asociación desde la portada.

Si no llega el email de acceso, el problema casi siempre está en el SMTP o en
los registros SPF/DKIM (secciones 8 y 10). Sin correo no se puede entrar, así
que conviene resolverlo antes de dar la instalación por terminada.

---

## 3. La versión: fijarla y actualizar

En `/opt/asocia/.env` hay dos líneas que mandan sobre la imagen:

```dotenv
APP_VERSION=1.0.0
GHCR_OWNER=mguadarrama
```

**En producción nunca se usa `latest`.** `APP_VERSION` fija la versión exacta:
así una actualización no cambia nada hasta que tú quieras, y puedes volver
atrás.

### Actualizar

1. Lee las notas de la nueva release.
2. **Haz una copia manual** antes de actualizar (sección 5.3), sobre todo si la
   release avisa de migraciones.
3. Cambia la versión:

   ```sh
   cd /opt/asocia
   sed -i 's/^APP_VERSION=.*/APP_VERSION=1.1.0/' .env
   docker compose pull
   docker compose up -d
   ```

4. Comprueba `docker compose ps`, `/health` y un par de pantallas.

### Volver a la versión anterior

```sh
sed -i 's/^APP_VERSION=.*/APP_VERSION=1.0.0/' .env
docker compose pull
docker compose up -d
```

Ojo: **volver atrás con la imagen no deshace una migración de base de datos**.
Si la versión nueva ya migró la base, hay que restaurar la copia que se hizo
antes de migrar (sección 6.2).

---

## 4. Qué hay dentro del servidor

```
/opt/asocia/
  compose.yml        servicios: app, caddy, litestream
  Caddyfile          HTTPS y proxy a la app
  litestream.yml     réplica de la base de datos al bucket
  .env               configuración y secretos (chmod 600, NO se versiona)

Volumen Docker `asocia_asocia-data` → /data dentro de los contenedores
  app.db             base de datos SQLite
  app.db-wal         diario de SQLite (modo WAL)
  app.db-shm
  keys/              claves de Data Protection (cookies y formularios)
  backups/           copias de antes de aplicar migraciones
  uploads/           logo de la asociación y justificantes (documents/)
```

La imagen incluye la app de React ya compilada (en `/app/wwwroot/app`): no hay
que compilar nada al desplegar ni instalar Node en el servidor, y el
procedimiento de instalación y actualización es el mismo de siempre.

La app no publica ningún puerto en el servidor: solo Caddy llega a ella por la
red interna de Docker. Caddy sí abre 80 y 443. La app confía en las cabeceras
`X-Forwarded-For` y `X-Forwarded-Proto` porque `compose.yml` pone
`Asocia__BehindProxy=true`, así que el límite de peticiones por IP no se
convierte en una cuota global.

**Detrás de un Cloudflare Tunnel** (`navegador → Cloudflare → cloudflared →
proxy → app`) ese razonamiento se rompe: el proxy recibe la conexión de
`cloudflared` y no confía en su `X-Forwarded-For`, así que la app ve la IP de
`cloudflared` y los dos límites por IP (pedir un enlace de acceso y mostrar el
email y el teléfono de la portada) pasan a ser una única cuota compartida por
toda la instalación. Cloudflare envía la IP real del cliente en la cabecera
`CF-Connecting-IP`, que llega intacta a la app. Para ese despliegue, añade a
`.env`:

```dotenv
Asocia__ClientIpHeader=CF-Connecting-IP
```

Con `Asocia__BehindProxy=true` (que `compose.yml` ya pone) y esta variable
rellena, la app toma la IP del cliente de esa cabecera en lugar de
`X-Forwarded-For`, y cada cliente tiene su propio contador. La variable va
vacía por defecto —que es el comportamiento de siempre— y, si la cabecera
falta o no contiene una IP válida, se ignora y se sigue con el comportamiento
actual.

> **Aviso de seguridad:** una cabecera así solo es fiable si la app **no** es
> accesible sin pasar por Cloudflare. Si cualquiera puede llegar a la app por
> otro camino (un puerto publicado, un segundo proxy…), puede falsificar
> `CF-Connecting-IP` con una IP distinta en cada petición y saltarse los
> límites por IP. Activa esta opción únicamente cuando todo el tráfico a la
> app entra por el túnel de Cloudflare.

El endpoint `/health` es público, pero no cuenta nada: responde `Healthy`
(200) o `Unhealthy` (503) y comprueba que SQLite responde. Es el que usa el
`HEALTHCHECK` de la imagen y el que se puede usar desde fuera para vigilar.

Toda la configuración de la instalación va en `.env` (el instalador lo escribe
y `.env.example` documenta cada variable), **salvo la zona horaria**: se elige
en **Ajustes → Asociación** y se guarda en la base de datos, junto con el
nombre, el CIF y el logo. Por defecto es `Europe/Madrid`; afecta al límite
diario de emails y al cálculo de fechas.

### Analítica opcional de la portada con Umami

La analítica está **desactivada por defecto**. Si la asociación tiene un Umami
propio, puede medir únicamente las visitas de la portada pública (`/`) añadiendo
estas dos variables a `/opt/asocia/.env`:

```dotenv
Asocia__Analytics__UmamiScriptUrl=https://umami.example.org/script.js
Asocia__Analytics__UmamiWebsiteId=3f6b21a4-36f2-4f92-a0f9-8b4c6e13b27d
```

La URL es la del script que muestra la configuración del sitio en Umami y el
identificador es su GUID. La URL tiene que ser absoluta y HTTPS (se permite HTTP
solo en `localhost`). Si falta alguno de los dos valores, la aplicación no
inyecta analítica; si alguno no es válido, además deja un aviso en el log al
arrancar.

**Nunca se envían datos de la intranet `/app`**, tampoco al navegar desde la
portada sin recargar la página. Umami hace esta medición sin cookies, por lo que
no hace falta mostrar un banner de cookies. Para desactivarla, deja las dos
variables vacías y ejecuta `cd /opt/asocia && docker compose up -d`.

---

## 5. Copias de seguridad

Hay **dos copias** que se complementan.

### 5.1. Litestream: copia continua al bucket

El servicio `litestream` replica `/data/app.db` cada 10 segundos en el bucket
configurado (OVH, R2 o B2). Además:

- guarda una copia completa cada 24 horas;
- conserva **30 días** de historial (`snapshot.retention: 720h` en
  `deploy/litestream.yml`);
- permite restaurar a un momento concreto, no solo a la última copia.

Comprobación rápida:

```sh
cd /opt/asocia
docker compose logs --tail=50 litestream
```

Tiene que aparecer el bucket y mensajes de replicación sin errores. En el panel
del proveedor se ven los ficheros dentro de la carpeta `LITESTREAM_PATH` (por
defecto `asocia`).

#### Cifrado de las copias

**Litestream 0.5.18 no admite cifrado en el cliente** (la opción `age` que
tenía la versión 0.3 se rechaza al arrancar con el error «age encryption is
not currently supported»; se retiró en el refactor del formato LTX). La
alternativa que sí soporta esta versión es **SSE-C**: el bucket cifra cada
objeto con una clave de 32 bytes que le envía Litestream en cada petición
(`sse-customer-key`, disponible desde 0.5.6). OVH Object Storage, Cloudflare
R2 y Backblaze B2 admiten SSE-C en su API compatible con S3.

1. Genera una clave y guárdala **fuera del servidor** (gestor de contraseñas o
   copia física). Sin ella, las copias cifradas no se pueden restaurar:

   ```sh
   openssl rand 32 | base64
   ```

2. Añádela a `/opt/asocia/.env` (el fichero ya tiene permisos `600`):

   ```dotenv
   LITESTREAM_SSE_CUSTOMER_KEY=<la clave en base64>
   ```

3. **Si la instalación ya estaba replicando**, sus objetos antiguos no están
   cifrados con esa clave y Litestream no podrá leerlos al enviar las
   cabeceras SSE-C. Cambia la carpeta de destino para empezar una réplica
   nueva y conserva la anterior hasta comprobar la nueva:

   ```dotenv
   LITESTREAM_PATH=asocia-ssc
   ```

   Después, `docker compose up -d litestream` y revisa los logs. Cuando la
   nueva carpeta tenga copias y hayas probado una restauración (sección 6.3),
   puedes borrar la carpeta antigua del bucket. En una instalación nueva no
   hace falta cambiar la ruta.

4. Comprueba en los logs que no hay errores de SSE-C y que la restauración
   funciona. Para restaurar hace falta el mismo `.env` con la clave; si se
   pierde, los objetos cifrados son irrecuperables.

Si prefieres no gestionar la clave, OVH ofrece **SSE-OMK** (clave gestionada
por OVH, transparente al leer) que se activa en el bucket; protege los datos en
reposo, pero la clave no está en manos de la asociación. Las tres opciones se
documentan en la guía de OVH «Encrypt your server-side objects with SSE-C or
SSE-OMK».

La sintaxis de `deploy/litestream.yml` se comprobó con un analizador YAML
sustituyendo antes las variables `${...}` por valores de ejemplo, tanto con la
clave SSE-C rellena como vacía. Los tests de la aplicación no ejecutan
Litestream: la prueba real es revisar sus logs y restaurar una copia
(sección 6.3).

**Qué NO copia Litestream:** solo la base de datos. El logo y los
**justificantes de gastos e ingresos** (`uploads/`) y las claves (`keys/`) no
están en el bucket. Las claves se pueden regenerar (los socios tendrán que
volver a entrar); el logo se puede volver a subir, pero **los justificantes no
se pueden recuperar de la base de datos**: el fichero solo vive en
`/data/uploads/documents/`. Copia esas dos carpetas aparte (incluye `uploads`
completa, que ya lleva el logo y los justificantes):

```sh
docker run --rm -v asocia_asocia-data:/data -v "$PWD:/backup" alpine \
  tar czf /backup/asocia-ficheros-$(date +%F).tar.gz -C /data keys uploads
```

Guarda ese fichero fuera del servidor.

### 5.2. Copia automática antes de migrar

Cada vez que la app arranca y encuentra migraciones pendientes en una base de
datos que ya existía, guarda una copia **antes** de aplicarlas:

```
/data/backups/app-<versión>-<fecha>.db
```

Por ejemplo `app-1.1.0-20261113-181500.db`. Es la red de seguridad para el caso
de "actualicé y la versión nueva rompe algo". Se hace con `VACUUM INTO`, que es
seguro con SQLite en modo WAL.

Listarlas:

```sh
docker run --rm -v asocia_asocia-data:/data alpine ls -lh /data/backups
```

No se borran solas: de vez en cuando elimina las más antiguas (deja las de las
últimas dos o tres actualizaciones).

### 5.3. Copia manual antes de una actualización importante

```sh
cd /opt/asocia
docker compose stop app litestream
docker run --rm -v asocia_asocia-data:/data -v "$PWD:/backup" alpine \
  cp /data/app.db /backup/app-$(date +%F-%H%M).db
docker compose start app litestream
```

Y descárgala al ordenador con `scp`.

El nombre del volumen depende del proyecto de Compose. Con `compose.yml` sin
tocar es `asocia_asocia-data`; compruébalo con `docker volume ls | grep asocia`.

---

## 6. Restaurar

### 6.1. Desde Litestream (el bucket)

Si las copias usan SSE-C (sección 5.1), el `.env` del servidor tiene que
conservar `LITESTREAM_SSE_CUSTOMER_KEY`: sin esa clave la restauración falla y
los objetos no se pueden recuperar. Los comandos de esta sección ya leen el
`.env` con `--env-file`.

Primero **para la app y Litestream** para que nadie escriba en la base de
datos:

```sh
cd /opt/asocia
docker compose stop app litestream
```

Borra los ficheros auxiliares de SQLite que hayan quedado:

```sh
docker run --rm -v asocia_asocia-data:/data alpine \
  rm -f /data/app.db-wal /data/app.db-shm
```

Restaura la última copia (la ruta `/data/app.db` es la del fichero de
configuración de Litestream):

```sh
docker run --rm \
  --env-file /opt/asocia/.env \
  -v asocia_asocia-data:/data \
  -v /opt/asocia/litestream.yml:/etc/litestream.yml:ro \
  litestream/litestream:0.5.18 \
  restore -force -integrity-check quick -o /data/app.db /data/app.db
```

Restaurar a un momento concreto (UTC). Sirve, por ejemplo, para deshacer un
borrado accidental:

```sh
docker run --rm \
  --env-file /opt/asocia/.env \
  -v asocia_asocia-data:/data \
  -v /opt/asocia/litestream.yml:/etc/litestream.yml:ro \
  litestream/litestream:0.5.18 \
  restore -force -integrity-check quick \
  -timestamp 2026-11-12T18:00:00Z \
  -o /data/app.db /data/app.db
```

Ver qué copias hay disponibles:

```sh
docker run --rm \
  --env-file /opt/asocia/.env \
  -v asocia_asocia-data:/data \
  -v /opt/asocia/litestream.yml:/etc/litestream.yml:ro \
  litestream/litestream:0.5.18 \
  ltx -level all /data/app.db
```

Antes de tocar la base de producción se puede restaurar a otro fichero y mirar
que está bien (el fichero queda en `/data/comprobacion.db` del volumen):

```sh
docker run --rm \
  --env-file /opt/asocia/.env \
  -v asocia_asocia-data:/data \
  -v /opt/asocia/litestream.yml:/etc/litestream.yml:ro \
  litestream/litestream:0.5.18 \
  restore -integrity-check quick -o /data/comprobacion.db /data/app.db
```

Cuando termines:

```sh
docker compose start app litestream
docker compose ps
curl -fsS https://asocia.miasociacion.org/health
```

### 6.2. Desde la copia de antes de migrar

Si el problema es una actualización reciente:

```sh
cd /opt/asocia
docker compose stop app litestream

# Elige el fichero bueno de /data/backups
docker run --rm -v asocia_asocia-data:/data alpine \
  sh -c 'ls -lh /data/backups'

docker run --rm -v asocia_asocia-data:/data alpine \
  sh -c 'cp /data/backups/app-1.0.0-20261113-181500.db /data/app.db &&
         rm -f /data/app.db-wal /data/app.db-shm'

# Vuelve a la versión anterior en .env y arranca
docker compose up -d
```

### 6.3. Probar la restauración de verdad

Una copia que nunca se ha restaurado no es una copia. Una vez al año, en un
servidor de pruebas o en una carpeta temporal del mismo servidor:

```sh
mkdir -p /tmp/asocia-prueba
docker run --rm --env-file /opt/asocia/.env \
  -v /tmp/asocia-prueba:/data \
  -v /opt/asocia/litestream.yml:/etc/litestream.yml:ro \
  litestream/litestream:0.5.18 \
  restore -o /data/app-prueba.db /data/app.db
```

Y comprueba con `sqlite3 /tmp/asocia-prueba/app-prueba.db 'select count(*) from Members;'`
(o ábrela con cualquier visor de SQLite).

---

## 7. Correo: registros DNS

Para que los emails (enlaces de acceso, avisos, convocatorias) lleguen y no
caigan en spam, el dominio necesita **SPF**, **DKIM** y **DMARC**. Brevo los
muestra en su panel (**Senders & IP → Domains → Authenticate this domain**);
copia los valores exactos de ahí. Como orientación:

| Tipo | Nombre | Valor |
|---|---|---|
| TXT | `asocia.miasociacion.org` | `v=spf1 include:spf.brevo.com ~all` |
| CNAME | el que indique Brevo (uno o dos, con `_domainkey` en el nombre) | el que indique Brevo |
| TXT | `_dmarc.asocia.miasociacion.org` | `v=DMARC1; p=quarantine; rua=mailto:dmarc@miasociacion.org; adkim=r; aspf=r; pct=100` |

- **SPF** dice qué servidores pueden enviar en nombre del dominio. Solo puede
  haber **un** registro SPF por nombre; si ya hay uno, añade el `include` dentro
  de ese, no crees otro.
- **DKIM** firma cada mensaje. Es lo que más pesa para no acabar en spam; no lo
  dejes sin poner.
- **DMARC** le dice al receptor qué hacer si un mensaje no pasa SPF/DKIM. Empieza
  con `p=quarantine`; cuando todo funcione, puedes subir a `p=reject`.

El remitente (`Email__FromAddress`) tiene que ser del dominio autenticado. La
dirección de respuesta (`Email__ReplyTo`) puede ser otra, por ejemplo el Gmail
de contacto de la asociación: así las respuestas llegan ahí aunque el envío
salga por Brevo.

Comprobación (puede tardar en propagarse):

```sh
dig +short TXT asocia.miasociacion.org
dig +short TXT _dmarc.asocia.miasociacion.org
```

Los envíos pasan por una **cola** (`/Email/Outbox`, solo para administradores).
Si se supera `Email__DailyLimit`, los mensajes esperan al día siguiente y no se
pierden. Los enlaces de acceso tienen prioridad.

### 7.1. Buzón de justificantes por IMAP (opcional)

La asociación puede tener un correo dedicado (por ejemplo `facturas@dominio`)
del que Asocia recoge los adjuntos como **justificantes pendientes** de
vincular a un movimiento del banco o de caja. Es opcional: si no se configura,
el buzón está apagado y la app no se conecta a ningún servidor.

Se configura solo con variables del `.env` (nunca en la base de datos):

| Variable | Por defecto | Qué es |
|---|---|---|
| `Inbox__Imap__Host` | vacío | Servidor IMAP. **Vacío = buzón apagado.** |
| `Inbox__Imap__Port` | `993` | Puerto IMAP. |
| `Inbox__Imap__Security` | `SslOnConnect` | `SslOnConnect` (993), `StartTls` (143) o `None` (solo local). |
| `Inbox__Imap__User` | vacío | Usuario del buzón. |
| `Inbox__Imap__Password` | vacío | Contraseña o contraseña de aplicación. |
| `Inbox__Imap__Folder` | `INBOX` | Carpeta que se lee. |
| `Inbox__Imap__PollSeconds` | `300` | Cada cuántos segundos se mira (mínimo 5). |
| `Inbox__AllowedSenders` | vacío | Emails extra autorizados, separados por comas. |

**Quién puede enviar.** Solo se aceptan mensajes cuyo remitente sea el email de
un socio con rol de **Tesorero o Admin**, o una dirección de
`Inbox__AllowedSenders`. El resto se mueve a `Asocia/Rechazados` sin guardar
nada. Los mensajes aceptados se archivan en `Asocia/Procesados`; si el servidor
no deja crear carpetas o mover, se marcan como leídos. Los adjuntos se
comprueban igual que los subidos a mano: PDF, JPEG, PNG, HEIC o WebP por la
**firma** del fichero y el mismo tamaño máximo.

**Límite conocido:** la dirección del remitente se puede falsificar. Esta
comprobación evita errores y envíos accidentales, pero no es una barrera de
seguridad: no publiques el buzón más de lo necesario y revisa los justificantes
antes de vincularlos.

**Estado.** En **Ajustes → Asociación** (solo el Admin) aparece una línea con el
estado del buzón: apagado, funcionando, último error y hora de la última
lectura. El estado vive en memoria: al reiniciar la app se reinicia.

Los justificantes que llegan por email se distinguen en **Caja →
Justificantes** con la etiqueta «Por email» y el nombre o la dirección de quien
lo envió.

---

## 8. Importar los socios iniciales

La app trae el registro de socios vacío. Para no darlos de alta uno a uno,
importa un CSV:

1. Entra como administrador o secretario.
2. Ve a **Socios → Importar**.
3. Descarga el **CSV de ejemplo** desde esa misma página (enlace "Descargar
   ejemplo") y úsalo como plantilla.
4. Columnas obligatorias, separadas por `;` o `,`:

   ```
   MemberNumber;FirstName;LastName;Email;Phone;NationalId;JoinedOn
   ```

   Opcionales: `Alias`, `CoHolderName` y `Notes`. Si un CSV antiguo trae
   `BirthDate` o `Address`, esas columnas se ignoran: Asocia ya no guarda esos
   datos. Las fechas van en
   `dd/MM/yyyy` o `yyyy-MM-dd`. La codificación puede ser UTF-8 (con o sin BOM)
   o Windows-1252 (la que suele exportar Excel).
5. Sube el fichero: primero aparece una **vista previa** con las filas válidas y
   los errores de cada línea. No se guarda nada hasta que confirmas.
6. Corrige el CSV y repite si hay errores, o confirma para importar las filas
   válidas.

Después, en **Ajustes → Roles**, asigna tesorero, secretario y presidente. Los
socios entran solos con su email en la pantalla de acceso (enlace mágico): no
hay contraseñas que repartir.

---

## 9. Operación del día a día

```sh
cd /opt/asocia

docker compose ps                     # estado
docker compose logs -f app            # registros de la app
docker compose logs -f caddy          # HTTPS y peticiones
docker compose logs -f litestream     # copias
docker compose restart app            # reiniciar solo la app
docker compose down && docker compose up -d   # reiniciar todo
```

El arranque aplica las migraciones pendientes automáticamente y crea la copia
previa en `/data/backups`. No hay que ejecutar nada a mano.

### Importar el extracto del banco

En **Banco → Importar extracto** se sube el `.xls` de movimientos que exporta
la web de **CaixaBank** o la de **Caixa d'Enginyers** (el de esta última es en
realidad HTML). El banco se reconoce por el contenido del fichero: no hay que
elegirlo.

### Exportar la contabilidad para la gestoría

En **Caja → Exportar para la gestoría** se descargan los movimientos del banco
y de la caja de un periodo, en dos ficheros pensados para que los abra la
gestoría con Excel:

- **`contabilidad-<desde>-<hasta>.csv`**: una fila por movimiento, con la fecha,
  el tipo de cuenta (banco o caja), el nombre de la cuenta, el concepto, el
  importe con signo (positivo ingreso, negativo gasto), si es ingreso o gasto,
  la categoría, el número y el nombre del socio y su NIF cuando es una cuota,
  si está clasificado o sin clasificar, y la referencia del cobro de cuota
  cuando la hay. Los movimientos sin clasificar salen igual, marcados, para que
  se vea qué falta.
- **`contabilidad-resumen-<desde>-<hasta>.csv`**: los totales por categoría del
  mismo periodo, separando ingresos y gastos. Las cuotas de socios y lo que
  falta por clasificar van en su propio grupo; los traspasos, aparte.

Los dos llevan **UTF-8 con BOM**, separador `;`, fechas en `dd/mm/aaaa` e
importes con coma decimal y sin separador de miles: Excel en España los abre
directamente. El periodo máximo es de **dos años**; para más, se hacen varios
ficheros. Las cabeceras salen en el idioma de la interfaz (catalán o
castellano).

El fichero lleva el NIF de los socios: mándalo a la gestoría por un canal
seguro y no lo dejes en sitios públicos.

---

## 10. Si algo falla

### La web no abre o da 502

Caddy está bien pero la app no responde. Mira:

```sh
cd /opt/asocia
docker compose ps
docker compose logs --tail=100 app
```

- Si `app` reinicia en bucle, el log suele decir por qué (volumen mal montado,
  permisos, base de datos corrupta).
- `curl -fsS http://127.0.0.1:8080/health` no vale desde fuera: la app no
  publica el puerto. Usa `docker compose exec app curl -fsS http://127.0.0.1:8080/health`.
- Si `/health` dice `Unhealthy`, la base de datos no se puede leer. Revisa el
  volumen (`docker volume ls`) y, si hace falta, restaura (sección 6).

### Caddy no consigue el certificado

```sh
docker compose logs --tail=100 caddy
```

Casi siempre es una de estas:

- el registro **A** no apunta todavía a la IP del VPS, o hay un AAAA que apunta
  a otro sitio;
- los puertos **80** o **443** están cerrados en el firewall del proveedor;
- hay otro servidor web usando el 80.

Corrige y reinicia Caddy: `docker compose restart caddy`.

### No llegan los emails

1. Mira `docker compose logs --tail=100 app` y la página **Emails** (cola).
2. Revisa en `.env` el host, el puerto, el usuario y la contraseña/clave SMTP.
   Con Brevo, la contraseña es una **clave SMTP**, no la de la cuenta.
3. Si el proveedor rechaza el remitente, el problema son SPF/DKIM (sección 7).
4. Prueba a pedir un enlace de acceso a tu propio email: es la prueba más
   rápida.

### La copia de seguridad no avanza

```sh
docker compose logs --tail=100 litestream
```

Suele ser el endpoint, la región o las claves del bucket. Para R2 la región es
`auto`; para B2 el endpoint es `https://s3.<región>.backblazeb2.com` y el
bucket incluye el nombre de la cuenta. Las claves tienen que poder escribir en
el bucket.

### Se ha llenado el disco

```sh
df -h
docker system df
```

Suele ser el historial de Docker (imágenes viejas) o las copias de
`/data/backups`. Borra imágenes antiguas con `docker image prune` y copias
viejas con cuidado (deja siempre las dos últimas).

### Quiero empezar de cero

**Esto borra todos los datos.** Solo si es lo que quieres:

```sh
cd /opt/asocia
docker compose down
docker volume rm asocia_asocia-data
docker compose up -d
```

Después hay que volver a configurar la asociación y volver a importar los
socios.

### Nada de esto funciona

No borres el volumen ni el bucket. Guarda la salida de:

```sh
cd /opt/asocia
docker compose ps
docker compose logs --tail=200
```

y pide ayuda con eso a mano (o abre un issue en el repositorio, **sin datos de
socios ni credenciales**).
