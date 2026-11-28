# Asocia

[![CI](https://github.com/mguadarrama/asocia/actions/workflows/ci.yml/badge.svg)](https://github.com/mguadarrama/asocia/actions/workflows/ci.yml)

**La web gratuita y de código abierto para tu asociación.**
*El web gratuït i de codi obert per a la teva associació.*

Asocia ayuda a las asociaciones sin ánimo de lucro a llevar su día a día: el registro de socios, las cuotas, la tesorería (con importación del extracto bancario), las asambleas y las actas. Cada asociación instala su propia copia y sus datos se quedan en su servidor.

> 🚧 **En desarrollo.** Todavía no hay ninguna versión utilizable.

## Características previstas
- Registro de socios y área privada para cada socio.
- Cuotas, deudas y libro de caja.
- Importación de extractos bancarios (CaixaBank al principio) y emparejamiento de pagos con socios.
- Convocatorias, asistencia, delegaciones y actas de la Asamblea General y de la Junta.
- Interfaz en catalán y castellano.
- Acceso sin contraseñas, con enlace mágico por email.

## Tecnología
ASP.NET Core (.NET 10), Razor Pages + htmx, SQLite, Docker, Caddy y Litestream.

## Desarrollo

```sh
dotnet build   # compila sin avisos
dotnet test    # unitarios, integración y Playwright
```

Los tests de navegador (Playwright) necesitan instalar Chromium una vez:

```sh
pwsh tests/Asocia.E2E/bin/Debug/net10.0/playwright.ps1 install chromium
```

## Contribuir
Lee [AGENTS.md](AGENTS.md): es la guía del proyecto tanto para personas como para agentes de IA. **No subas nunca datos reales de ninguna asociación.**

## Licencia
[AGPL-3.0](LICENSE). Puedes usar, modificar y compartir Asocia gratis. Si la modificas y la ofreces como servicio, tienes que publicar tus cambios bajo la misma licencia.
