#!/usr/bin/env bash
# Pasa solo los tests de lo que ha cambiado respecto a una rama o un commit.
#
#   scripts/test-cambios.sh [base]          (por defecto, origin/react)
#   scripts/test-cambios.sh --ver [base]    enseña qué pasaría, sin ejecutar
#   scripts/test-cambios.sh --todo          batería completa: solo si el usuario la pide
#
# La batería completa la pasa la CI en cada push. Reglas:
# - Core, Infrastructure, Resources o Web de un módulo -> sus tests de servicio;
# - Api/<Módulo> -> además, sus tests de API y el contrato OpenAPI;
# - Persistence -> tests de persistencia;
# - base común (Program.cs, Modules, paquetes, ayudas de tests) -> arranque,
#   plataforma y login;
# - un test modificado -> su clase;
# - React -> tests y compilación del cliente;
# - React o API -> tests de navegador.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"

only_show=0; all=0
case "${1:-}" in
  --ver) only_show=1; shift ;;
  --todo) all=1; shift ;;
  -*) echo "Opción desconocida: $1"; exit 2 ;;
esac
base="${1:-origin/react}"
from="$(git merge-base "$base" HEAD)"
files="$( { git diff --name-only "$from"; git ls-files --others --exclude-standard; } | sort -u)"

filters=(); client=0; e2e=0
add() { filters+=("FullyQualifiedName~$1"); }

while IFS= read -r f; do
  case "$f" in
    src/Asocia.Client/*) client=1; e2e=1 ;;
    src/Asocia.Infrastructure/Persistence/*) add Asocia.Tests.Persistence. ;;
    src/Asocia.Web/Api/*/*)
      m="$(cut -d/ -f4 <<<"$f")"
      add "Asocia.Tests.$m."; add "Asocia.Tests.Api.$m."; add ApiOpenApiTests; e2e=1 ;;
    src/Asocia.Web/Api/*) add Asocia.Tests.Api.Api; add Asocia.Tests.Smoke.; e2e=1 ;;
    src/Asocia.Web/Program.cs|src/Asocia.Web/Modules/*|src/Asocia.Web/*.csproj|src/Asocia.Web/appsettings*|Directory.*|global.json|tests/Asocia.Tests/Support/*|tests/Asocia.Tests/Api/ApiFixture.cs|tests/Asocia.Tests/*.csproj)
      add Asocia.Tests.Smoke.; add Asocia.Tests.Platform.; add Asocia.Tests.Auth. ;;
    src/Asocia.Web/Resources/*/*)
      add "Asocia.Tests.$(cut -d/ -f4 <<<"$f")."; add Asocia.Tests.Localization. ;;
    src/*/*/*) add "Asocia.Tests.$(cut -d/ -f3 <<<"$f")." ;;
    src/*.csproj) add Asocia.Tests.Smoke. ;;
    tests/Asocia.Tests/*.cs) add ".$(basename "$f" .cs)" ;;
    tests/Asocia.E2E/*) e2e=1 ;;
  esac
done <<<"$files"

filter="$(printf '%s\n' "${filters[@]:-}" | sed '/^$/d' | sort -u | paste -sd'|' -)"
if [ $all = 1 ]; then filter="FullyQualifiedName~Asocia.Tests."; client=1; e2e=1; fi
echo "Base: $base ($(git rev-parse --short "$from"))"
echo "Tests de .NET: ${filter:-ninguno}"
echo "Cliente: $([ $client = 1 ] && echo sí || echo no) · Navegador: $([ $e2e = 1 ] && echo sí || echo no)"
[ "$only_show" = 0 ] || exit 0

# Evita el límite de inotify de algunas máquinas.
export DOTNET_USE_POLLING_FILE_WATCHER=1 DOTNET_hostBuilder__reloadConfigOnChange=false
start=$SECONDS
if [ $client = 1 ] || [ $e2e = 1 ]; then
  [ -d src/Asocia.Client/node_modules ] || (cd src/Asocia.Client && npm ci)
  if [ $client = 1 ]; then (cd src/Asocia.Client && npm run check:colors && npm test); fi
  (cd src/Asocia.Client && npm run build)
fi
dotnet build -c Release
if [ -n "$filter" ]; then
  dotnet test tests/Asocia.Tests --no-build -c Release --filter "$filter"
fi
if [ $e2e = 1 ]; then dotnet test tests/Asocia.E2E --no-build -c Release; fi
echo "Todo en verde en $((SECONDS - start)) s."
