# Build stage: restore first, so a code-only change does not re-download the world.
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /source

COPY Directory.Build.props Directory.Packages.props global.json ./
COPY src/Folio.Domain/*.csproj          src/Folio.Domain/
COPY src/Folio.Application/*.csproj     src/Folio.Application/
COPY src/Folio.Infrastructure/*.csproj  src/Folio.Infrastructure/
COPY src/Folio.Api/*.csproj             src/Folio.Api/
RUN dotnet restore src/Folio.Api/Folio.Api.csproj

COPY src/ src/
RUN dotnet publish src/Folio.Api/Folio.Api.csproj -c Release -o /app --no-restore

# Runtime stage: no SDK, no source, and not running as root.
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app ./

RUN adduser --disabled-password --gecos "" --uid 5678 folio && chown -R folio /app
USER folio

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=3s --start-period=10s \
  CMD wget --spider -q http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "Folio.Api.dll"]
