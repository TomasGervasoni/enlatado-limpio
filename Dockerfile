# Dockerfile multi-stage para API ASP.NET Core 11 (net11.0)
# Se ubica en la raíz del repo y compila src/Api
# Imagen final non-root, alpine, lista para producción

# =============================================================================
# STAGE 1: Build (SDK)
# =============================================================================
FROM mcr.microsoft.com/dotnet/sdk:11.0-alpine AS build

# Argumentos de build para cache y metadatos
ARG BUILD_CONFIGURATION=Release
ARG VERSION=1.0.0

WORKDIR /src

# Copiar solo los .csproj primero para aprovechar cache de capas de Docker
# El orden importa: Domain y Data no tienen dependencias entre sí, Api depende de ambos
COPY ["src/Domain/Domain.csproj", "src/Domain/"]
COPY ["src/Data/Data.csproj", "src/Data/"]
COPY ["src/Api/Api.csproj", "src/Api/"]

# Restaurar dependencias del proyecto Api (arrastra Domain y Data)
# Pasar RuntimeIdentifier para que restore incluya assets para linux-musl-x64
RUN dotnet restore "src/Api/Api.csproj" -r linux-musl-x64

# Copiar todo el código fuente
COPY ["src/", "src/"]

# Publicar la API en modo Release, single-file false, ReadyToRun, Trim partial
# -r linux-musl-x64 para publicar para Alpine (musl)
# Dejamos que publish haga su propio restore para asegurar assets correctos
RUN dotnet publish "src/Api/Api.csproj" \
    -c ${BUILD_CONFIGURATION} \
    -o /app/publish \
    -r linux-musl-x64 \
    -p:PublishSingleFile=false \
    -p:PublishReadyToRun=true \
    -p:TrimMode=partial \
    -p:Version=${VERSION}

# =============================================================================
# STAGE 2: Runtime (ASP.NET Core runtime only, non-root)
# =============================================================================
FROM mcr.microsoft.com/dotnet/aspnet:11.0-alpine AS final

# Metadatos de la imagen (útiles para scanning, debugging, SBOM)
LABEL org.opencontainers.image.title="Ecommerce Enlatado API"
LABEL org.opencontainers.image.description="API multi-tenant para sistema de gestión comercial"
LABEL org.opencontainers.image.version="${VERSION}"
LABEL org.opencontainers.image.source="https://github.com/${GITHUB_REPOSITORY}"
LABEL org.opencontainers.image.licenses="MIT"

# Crear usuario non-root (UID 1000) sin shell, home dir mínimo
# Alpine usa adduser distinto a Debian/Ubuntu
RUN adduser -D -H -u 1000 -s /sbin/nologin appuser

WORKDIR /app

# Copiar artifacts publicados desde stage build, cambiando owner a appuser
COPY --from=build --chown=appuser:appuser /app/publish .

# Copiar entrypoint script (lee secrets y configura connection string)
COPY --chown=appuser:appuser docker-entrypoint.sh /app/docker-entrypoint.sh
RUN chmod +x /app/docker-entrypoint.sh

# Cambiar a usuario non-root ANTES de exponer puertos y healthcheck
USER appuser

# Configuración de entorno por defecto (pueden sobrescribirse en runtime)
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0 \
    DOTNET_GCServer=1 \
    DOTNET_ThreadPool_MinThreads=100

# Puerto que expone la aplicación (coincide con ASPNETCORE_URLS)
EXPOSE 8080

# Healthcheck nativo: wget incluido en alpine
# --start-period da tiempo a que la app inicie antes de empezar a chequear
HEALTHCHECK --interval=30s --timeout=3s --start-period=15s --retries=3 \
    CMD wget --no-verbose --tries=1 --spider http://localhost:8080/health || exit 1

# Punto de entrada: script que lee secrets y luego ejecuta la app
ENTRYPOINT ["/app/docker-entrypoint.sh"]