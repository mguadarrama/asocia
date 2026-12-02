# 202 — Compilar React en Docker y en la CI

Oleada 0 de la migración a API + React. Rama `task/202-build-docker-ci`, que sale de `react`. Aprobado por la persona responsable: cambiar el `Dockerfile` y los workflows de `.github/` (AGENTS.md, sección 6).

## Objetivo
Que la imagen Docker y la CI compilen y prueben la app de React (`src/Asocia.Client`, ver `src/Asocia.Client/README.md` y `docs/agentes/frontend.md`). Además, quitar el aviso de Node 20 de las acciones de GitHub.

## Qué hay que hacer

### 1. Dockerfile
- Nueva etapa `client` con `node:24-slim` (o `node:24-alpine`), anterior a la etapa de .NET:
  - copia primero `src/Asocia.Client/package.json` y `package-lock.json`;
  - ejecuta `npm ci`;
  - después copia el resto del cliente y `src/Asocia.Web/wwwroot`, que es donde escribe Vite;
  - por último ejecuta `npm run build`.
- La etapa de .NET copia el resultado (`src/Asocia.Web/wwwroot/app`) **antes** de `dotnet publish`, para que la app de React vaya dentro de lo publicado.
- **La imagen final no lleva Node** y sigue igual en todo lo demás: el usuario `app`, `/data`, el HEALTHCHECK y las variables.
- Revisa `.dockerignore`: tiene que excluir `node_modules` y `src/Asocia.Web/wwwroot/app`, pero **no** `src/Asocia.Client`.
- Si puedes ejecutar `docker build` en tu máquina, hazlo y comprueba que en la imagen existe `/app/wwwroot/app/index.html`. Si no puedes, dilo en el informe.

### 2. CI (`.github/workflows/ci.yml`)
- **Antes de los pasos de .NET**, añade `actions/setup-node` con Node 24 y la caché de npm (`cache-dependency-path: src/Asocia.Client/package-lock.json`). Después, en `src/Asocia.Client`, ejecuta `npm ci`, `npm run check:colors`, `npm test` y `npm run build`.
- **El build del cliente va antes de `dotnet test`**, para que los tests que sirven `/app` encuentren `wwwroot/app`.
- **Quita el aviso de Node 20:** sube cada acción (`actions/checkout`, `actions/setup-dotnet`, `actions/cache`, `actions/upload-artifact` y `actions/setup-node`) a su última versión principal que funcione con Node 24.
  - Compruébalo con `gh api repos/actions/<accion>/releases/latest --jq .tag_name`, o con la documentación de la acción.
  - No inventes versiones: si no puedes comprobarlo, deja `@v4` y dilo en el informe.
- Haz lo mismo en `.github/workflows/release.yml`: la etapa de Node se construye con Docker, así que allí probablemente solo haya que actualizar las versiones de las acciones. Revísalo.
- No cambies cuándo se ejecutan los workflows ni sus permisos.

### 3. Documentación
- `docs/despliegue.md`: una nota breve que diga que la imagen incluye la app de React compilada y que no hay que hacer nada distinto al desplegar.
- `src/Asocia.Client/README.md`: una línea que diga que la CI ejecuta `check:colors`, `test` y `build`.

## Ficheros que puedes tocar
`Dockerfile`, `.dockerignore`, `.github/workflows/ci.yml`, `.github/workflows/release.yml`, `docs/despliegue.md` y `src/Asocia.Client/README.md`.

## Ficheros que NO puedes tocar
Todo lo demás: código, tests, `package.json`, `compose.yml`, `Caddyfile`, Litestream y AGENTS.md. No hagas push ni merges: la CI de verdad la comprobará el orquestador cuando se suba.

## Terminada cuando
- La sintaxis YAML es válida. Compruébala con `python -c "import yaml,sys;yaml.safe_load(open(sys.argv[1]))" <fichero>`, o con lo que tengas a mano.
- `docker build` funciona, o el informe explica por qué no se ha podido probar.
- En local funcionan `npm ci`, `npm test` y `npm run build` en `src/Asocia.Client`, y después `dotnet build` sin avisos.
- Todo está en commits, en castellano.
