# Imagen de Asocia: compila con el SDK de .NET 10 y ejecuta con la imagen
# ligera de ASP.NET Core. La base de datos, las claves de Data Protection y
# las copias de antes de migrar viven en /data (volumen), nunca en la imagen.

# ---------- Etapa de compilacion ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Primero solo los ficheros de proyecto, para aprovechar la cache de capas
# cuando cambia el codigo pero no las dependencias.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Asocia.Core/Asocia.Core.csproj src/Asocia.Core/
COPY src/Asocia.Infrastructure/Asocia.Infrastructure.csproj src/Asocia.Infrastructure/
COPY src/Asocia.Web/Asocia.Web.csproj src/Asocia.Web/
RUN dotnet restore src/Asocia.Web/Asocia.Web.csproj

COPY src/ src/
RUN dotnet publish src/Asocia.Web/Asocia.Web.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

# ---------- Etapa de ejecucion ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# curl solo para el HEALTHCHECK. El usuario de la app no es root: la imagen
# oficial de ASP.NET Core ya trae el usuario `app` (uid 1654), que es el dueno
# de /data para que Docker cree el volumen con esos permisos.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /data \
    && chown -R app:app /data /app

COPY --from=build --chown=app:app /app/publish ./

# La app escucha en 8080 y guarda todo lo suyo en /data:
#   app.db                 base de datos SQLite (con WAL en app.db-wal)
#   keys/                  claves de Data Protection (cookies y antiforgery)
#   backups/               copia hecha antes de aplicar migraciones
#   uploads/               logo de la asociacion
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    Asocia__DataPath=/data \
    DOTNET_EnableDiagnostics=0

VOLUME ["/data"]
USER app
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
    CMD curl --fail --silent --show-error http://127.0.0.1:8080/health || exit 1

ENTRYPOINT ["dotnet", "Asocia.Web.dll"]
