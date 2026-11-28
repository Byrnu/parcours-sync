# Construit la publication autonome correspondant à l’architecture Docker demandée.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /source
COPY . .
RUN case "$TARGETARCH" in amd64) rid=linux-x64 ;; arm64) rid=linux-arm64 ;; *) exit 1 ;; esac \
    && dotnet publish src/ParcoursSync.Service -c Release -r "$rid" --self-contained true \
       -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o /publish \
    && mv /publish/ParcoursSync.Service /publish/parcours-sync-service

# L’étape d’exécution contient les dépendances natives nécessaires à la publication autonome.
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0
WORKDIR /app
COPY --from=build /publish/ ./
# Le compte applicatif possède le répertoire de données et le cache d’extraction local.
RUN mkdir -p /app/data && chown app:app /app/data
ENV DataPath=/app/data \
    DOTNET_BUNDLE_EXTRACT_BASE_DIR=/app/data/runtime
USER app
EXPOSE 5280
ENTRYPOINT ["/app/parcours-sync-service"]
