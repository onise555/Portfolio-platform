# Folio, as one process.
#
# DEPLOYMENT.md §2 makes the single process a requirement rather than a preference: three
# background services guard themselves with an in-process semaphore, which is a promise about one
# process and says nothing about two. So there is no worker image and no second replica here, and
# a rolling deploy that overlaps two containers would break the LinkRotChecker's unique index
# before it broke anything visible.
#
# Two stages. The build stage needs the SDK and the whole source tree; the runtime image needs
# neither, and shipping a compiler to production is a larger attack surface for no benefit.

# ---------------------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Project files first, restored on their own. Docker caches this layer on the manifests alone, so
# editing a .cs file does not re-download the package graph - which is most of the build time.
# The two Directory.*.props files are part of the manifest: the target framework and every
# package version live there, and a restore without them fails on a TargetFramework of ''.
COPY Folio.sln Directory.Build.props Directory.Packages.props ./
COPY src/Folio.Domain/Folio.Domain.csproj                       src/Folio.Domain/
COPY src/Folio.Application/Folio.Application.csproj             src/Folio.Application/
COPY src/Folio.Infrastructure/Folio.Infrastructure.csproj       src/Folio.Infrastructure/
COPY src/Folio.Migrations.Sqlite/Folio.Migrations.Sqlite.csproj src/Folio.Migrations.Sqlite/
COPY src/Folio.Migrations.SqlServer/Folio.Migrations.SqlServer.csproj src/Folio.Migrations.SqlServer/
COPY src/Folio.Api/Folio.Api.csproj                             src/Folio.Api/

# The API project rather than the solution: .dockerignore excludes tests/, so a solution restore
# would ask for projects that are not in the build context.
RUN dotnet restore src/Folio.Api/Folio.Api.csproj

COPY src/ src/

RUN dotnet publish src/Folio.Api/Folio.Api.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

# The migration bundle. DEPLOYMENT.md §1 is explicit that migrating is a deploy step and not a
# startup side effect - every instance racing to apply them, a failed migration taking the process
# into a restart loop, and no seam to roll back to. A bundle is how that is done without shipping
# the SDK: a standalone executable that applies migrations and exits.
RUN dotnet tool install --global dotnet-ef --version 8.* \
 && /root/.dotnet/tools/dotnet-ef migrations bundle \
      --project src/Folio.Migrations.Sqlite \
      --startup-project src/Folio.Api \
      --configuration Release \
      --self-contained --runtime linux-x64 \
      --output /app/publish/migrate \
 || echo "migration bundle not built; run dotnet ef from the repository instead"

# ---------------------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime

# curl is here for the health check below and nothing else. The aspnet image ships no HTTP client
# a shell can call, and a container that cannot answer "are you alive" to its own orchestrator is
# one that gets restarted on a guess.
RUN apt-get update \
 && apt-get install -y --no-install-recommends curl \
 && rm -rf /var/lib/apt/lists/*

WORKDIR /app

# Owned on the way in, not fixed up afterwards. A separate `chown -R /app` rewrites every file
# it touches into a new layer, and the first version of this image carried the whole publish
# output twice - 313MB of application and 313MB of the same bytes with a different owner.
COPY --from=build --chown=app:app /app/publish ./

# The two directories that are state. Everything else in this container is disposable, which is
# the property that makes redeploying safe.
RUN mkdir -p /data /media && chown app:app /data /media
VOLUME ["/data", "/media"]

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    ConnectionStrings__Folio="Data Source=/data/folio.db" \
    Database__Provider=Sqlite \
    Media__Root=/media

EXPOSE 8080

# /healthz/live, never /healthz/ready. A liveness probe that touched the database would restart a
# healthy process every time the database hiccuped, turning a brief outage into a crash loop -
# DEPLOYMENT.md §6 says so, and the two endpoints exist separately for exactly this reason.
HEALTHCHECK --interval=30s --timeout=3s --start-period=20s --retries=3 \
  CMD curl -fsS http://localhost:8080/healthz/live || exit 1

# Non-root. The aspnet image provides this user; nothing here needs to write outside the volumes.
USER app

ENTRYPOINT ["dotnet", "Folio.Api.dll"]
