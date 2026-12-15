# The API as a container image. Built by docker compose (see the root docker-compose.yml).

# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Built for the machine's own processor (amd64 or arm64, set by Docker). Without it the image carried the
# photo library's native files for every system, Windows and macOS included: about 450 MB never used.
ARG TARGETARCH

# Restore first, in its own layer: it only reruns when a project file or a package version changes.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Marketplace.Api/Marketplace.Api.csproj src/Marketplace.Api/
RUN dotnet restore src/Marketplace.Api/Marketplace.Api.csproj -a "$TARGETARCH"

COPY src/ src/
RUN dotnet publish src/Marketplace.Api/Marketplace.Api.csproj -c Release -a "$TARGETARCH" --self-contained false -o /app --no-restore

# ---- run ----
FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app

# Uploaded photos live in a volume mounted here. The folder must belong to the non-root user.
RUN mkdir -p /data/uploads && chown "$APP_UID" /data/uploads

COPY --from=build /app .

# The image's built-in non-root user: a bug in the API cannot change the container.
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Storage__RootPath=/data/uploads
EXPOSE 8080

# Without arguments the API starts; "setup", "user:create" ... run maintenance commands.
ENTRYPOINT ["dotnet", "Marketplace.Api.dll"]
