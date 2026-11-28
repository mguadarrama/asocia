#!/usr/bin/env bash
#
# Instalador de Asocia para Debian y Ubuntu.
#
#   sudo bash install.sh
#
# Hace todo lo necesario en un servidor nuevo: instala Docker si falta, crea
# /opt/asocia, descarga los ficheros de la release indicada en ASOCIA_VERSION,
# pregunta los datos de la asociacion y arranca la app con Caddy y Litestream.
#
# Es idempotente: si /opt/asocia/.env ya existe no lo vuelve a preguntar ni lo
# sobrescribe; solo actualiza los ficheros de la release y reinicia los
# servicios con `docker compose up -d`.
#
# Variables de entorno opcionales:
#   ASOCIA_VERSION  version a instalar, sin la `v` (por ejemplo 1.0.0)
#   ASOCIA_REPO     repositorio de GitHub (por defecto mguadarrama/asocia)
#   INSTALL_DIR     carpeta de instalacion (por defecto /opt/asocia)
#   GHCR_OWNER      propietario de la imagen en ghcr.io

set -euo pipefail

ASOCIA_REPO="${ASOCIA_REPO:-mguadarrama/asocia}"
ASOCIA_VERSION="${ASOCIA_VERSION:-}"
INSTALL_DIR="${INSTALL_DIR:-/opt/asocia}"
GHCR_OWNER="${GHCR_OWNER:-mguadarrama}"

bold() { printf '\n\033[1m%s\033[0m\n' "$*"; }
info() { printf '  %s\n' "$*"; }
warn() { printf '  Aviso: %s\n' "$*" >&2; }
die() {
    printf '\nError: %s\n' "$*" >&2
    exit 1
}

# ask "pregunta" ["valor por defecto"] -> escribe la respuesta por stdout.
ask() {
    local prompt="$1"
    local default="${2:-}"
    local answer=""

    if [ -n "$default" ]; then
        read -r -p "$prompt [$default]: " answer || true
        printf '%s' "${answer:-$default}"
    else
        read -r -p "$prompt: " answer || true
        printf '%s' "$answer"
    fi
}

# Pregunta sin mostrar lo que se escribe (contrasenas y claves).
ask_secret() {
    local prompt="$1"
    local answer=""

    read -r -s -p "$prompt: " answer || true
    printf '\n' >&2
    printf '%s' "$answer"
}

require_root() {
    if [ "$(id -u)" -ne 0 ]; then
        die "Ejecuta el instalador con sudo: sudo bash install.sh"
    fi
}

check_os() {
    if [ ! -r /etc/os-release ]; then
        die "No se puede leer /etc/os-release: este instalador solo vale para Debian y Ubuntu."
    fi

    # shellcheck source=/dev/null
    . /etc/os-release

    case "${ID:-}" in
        debian | ubuntu) ;;
        *) die "Sistema no soportado (${ID:-desconocido}). Este instalador solo vale para Debian y Ubuntu." ;;
    esac
}

check_version() {
    if [ -z "$ASOCIA_VERSION" ]; then
        ASOCIA_VERSION="$(ask "Version de Asocia que quieres instalar (por ejemplo 1.0.0)")"
    fi

    ASOCIA_VERSION="${ASOCIA_VERSION#v}"

    if ! printf '%s' "$ASOCIA_VERSION" | grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+$'; then
        die "Version no valida: '${ASOCIA_VERSION}'. Usa el formato X.Y.Z, por ejemplo 1.0.0."
    fi
}

install_docker() {
    if ! command -v curl >/dev/null 2>&1; then
        info "Instalando curl (lo necesita el instalador)."
        apt-get update
        apt-get install -y --no-install-recommends curl ca-certificates
    fi

    if command -v docker >/dev/null 2>&1; then
        info "Docker ya esta instalado."
    else
        bold "Instalando Docker"
        curl -fsSL https://get.docker.com -o /tmp/get-docker.sh \
            || die "No se pudo descargar el instalador de Docker."
        sh /tmp/get-docker.sh
        rm -f /tmp/get-docker.sh
    fi

    if command -v systemctl >/dev/null 2>&1; then
        systemctl enable --now docker
    fi

    docker compose version >/dev/null 2>&1 \
        || die "Falta el plugin 'docker compose'. Instala el paquete docker-compose-plugin."
}

prepare_dir() {
    mkdir -p "$INSTALL_DIR"
    chmod 755 "$INSTALL_DIR"
}

download_files() {
    local base="https://github.com/${ASOCIA_REPO}/releases/download/v${ASOCIA_VERSION}"
    local file=""

    bold "Descargando los ficheros de Asocia ${ASOCIA_VERSION}"
    for file in compose.yml Caddyfile litestream.yml .env.example; do
        info "$file"
        curl -fsSL "${base}/${file}" -o "${INSTALL_DIR}/${file}.tmp" \
            || die "No se pudo descargar ${file} de la release v${ASOCIA_VERSION} (${base})."
        mv "${INSTALL_DIR}/${file}.tmp" "${INSTALL_DIR}/${file}"
    done
}

env_line() {
    printf '%s=%s\n' "$1" "$2"
}

write_env() {
    local target="${INSTALL_DIR}/.env"
    local domain=""
    local culture=""
    local admin_email=""
    local smtp_host=""
    local smtp_port=""
    local smtp_user=""
    local smtp_password=""
    local from_address=""
    local reply_to=""
    local bucket_endpoint=""
    local bucket_region=""
    local bucket=""
    local bucket_path=""
    local access_key=""
    local secret_key=""

    if [ -e "$target" ]; then
        bold "El fichero ${target} ya existe"
        info "No se toca. Si quieres cambiarlo, editalo a mano y ejecuta:"
        info "  cd ${INSTALL_DIR} && docker compose up -d"
        return
    fi

    bold "Datos de la asociacion"

    domain="$(ask "Dominio publico (sin https://)")"
    while [ -z "$domain" ]; do
        warn "El dominio es obligatorio."
        domain="$(ask "Dominio publico (sin https://)")"
    done
    domain="${domain#https://}"
    domain="${domain#http://}"
    domain="${domain%/}"

    culture="$(ask "Idioma por defecto de la interfaz (es o ca)" "es")"
    if [ "$culture" != "es" ] && [ "$culture" != "ca" ]; then
        warn "Idioma no reconocido; se usa es."
        culture="es"
    fi

    admin_email="$(ask "Email del administrador inicial")"
    while [ -z "$admin_email" ]; do
        warn "El email del administrador es obligatorio: con el se entra la primera vez."
        admin_email="$(ask "Email del administrador inicial")"
    done

    bold "Correo saliente (SMTP)"
    info "Brevo es el proveedor de referencia; tambien vale el SMTP de Gmail o cualquier otro."
    smtp_host="$(ask "Servidor SMTP" "smtp-relay.brevo.com")"
    smtp_port="$(ask "Puerto SMTP" "587")"
    smtp_user="$(ask "Usuario SMTP")"
    smtp_password="$(ask_secret "Contrasena o clave SMTP")"
    if [ -z "$smtp_password" ]; then
        warn "Sin contrasena no se podran enviar emails (ni los enlaces de acceso)."
    fi

    from_address="$(ask "Remitente de los emails" "no-reply@${domain}")"
    reply_to="$(ask "Direccion de respuesta (Reply-To)" "$admin_email")"

    bold "Copias de seguridad (almacenamiento compatible con S3)"
    info "El bucket tiene que existir ya. Vale OVH Object Storage, Cloudflare R2 o Backblaze B2."
    bucket_endpoint="$(ask "Endpoint S3 (por ejemplo https://s3.gra.cloud.ovh.net)")"
    while [ -z "$bucket_endpoint" ]; do
        warn "El endpoint es obligatorio."
        bucket_endpoint="$(ask "Endpoint S3 (por ejemplo https://s3.gra.cloud.ovh.net)")"
    done

    bucket_region="$(ask "Region del bucket (R2 usa auto)")"
    bucket="$(ask "Nombre del bucket")"
    while [ -z "$bucket" ]; do
        warn "El bucket es obligatorio."
        bucket="$(ask "Nombre del bucket")"
    done

    bucket_path="$(ask "Carpeta dentro del bucket" "asocia")"
    access_key="$(ask_secret "Access key del bucket")"
    secret_key="$(ask_secret "Secret key del bucket")"

    bold "Guardando ${target}"

    # umask 077 + chmod 600: el .env tiene contrasenas y claves.
    umask 077
    {
        env_line "DOMAIN" "$domain"
        env_line "APP_VERSION" "$ASOCIA_VERSION"
        env_line "GHCR_OWNER" "$GHCR_OWNER"
        printf '\n'
        env_line "Auth__PublicBaseUrl" "https://${domain}"
        env_line "Auth__BootstrapAdminEmail" "$admin_email"
        printf '\n'
        env_line "Email__Smtp__Host" "$smtp_host"
        env_line "Email__Smtp__Port" "$smtp_port"
        env_line "Email__Smtp__Security" "StartTls"
        env_line "Email__Smtp__User" "$smtp_user"
        env_line "Email__Smtp__Password" "$smtp_password"
        env_line "Email__FromAddress" "$from_address"
        env_line "Email__FromName" "Asocia"
        env_line "Email__ReplyTo" "$reply_to"
        env_line "Email__DailyLimit" "300"
        printf '\n'
        env_line "Asocia__DefaultCulture" "$culture"
        printf '\n'
        env_line "LITESTREAM_ENDPOINT" "$bucket_endpoint"
        env_line "LITESTREAM_REGION" "$bucket_region"
        env_line "LITESTREAM_BUCKET" "$bucket"
        env_line "LITESTREAM_PATH" "$bucket_path"
        env_line "LITESTREAM_ACCESS_KEY_ID" "$access_key"
        env_line "LITESTREAM_SECRET_ACCESS_KEY" "$secret_key"
    } >"$target"

    chmod 600 "$target"
    info "Creado ${target} (permisos 600)."
}

start_stack() {
    cd "$INSTALL_DIR"

    bold "Descargando la imagen de Asocia ${ASOCIA_VERSION}"
    docker compose pull

    bold "Arrancando Asocia"
    docker compose up -d
    docker compose ps
}

main() {
    local site_domain=""

    require_root
    check_os
    check_version

    bold "Instalando Asocia ${ASOCIA_VERSION} en ${INSTALL_DIR}"
    install_docker
    prepare_dir
    download_files
    write_env

    start_stack

    site_domain="$(grep -m1 '^DOMAIN=' "${INSTALL_DIR}/.env" | cut -d= -f2- || true)"

    bold "Listo"
    info "Abre https://${site_domain} en unos minutos:"
    info "Caddy tiene que pedir el certificado a Let's Encrypt la primera vez."
    info ""
    info "Ver el estado:      cd ${INSTALL_DIR} && docker compose ps"
    info "Ver los registros:  cd ${INSTALL_DIR} && docker compose logs -f app"
    info "Actualizar:         cambia APP_VERSION en ${INSTALL_DIR}/.env y ejecuta"
    info "                    docker compose pull && docker compose up -d"
    info ""
    info "Documentacion completa: docs/despliegue.md del repositorio de Asocia."
}

main "$@"
