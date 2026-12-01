# ESTR Migrator: applies and verifies the numbered migrations, creates tenants and users. Runs once per deployment, as estr_migrator (acting as the NOLOGIN owner estr_owner; never a superuser).
# Build context is the repository root:  docker build -f deploy/docker/Migrator.Dockerfile .
ARG SDK_IMAGE=mcr.microsoft.com/dotnet/sdk:10.0@sha256:8c6edfb26c85153f236d26efebd9ad349aec403583f343f201ee67838b23658d
ARG RUNTIME_IMAGE=mcr.microsoft.com/dotnet/aspnet:10.0@sha256:aac50ceef10391e78a899e3d2ccd00bbafa2dcb56ccf4586cbccf00edb84fc21

FROM ${SDK_IMAGE} AS build
WORKDIR /src
ENV DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY eng ./eng
COPY database ./database
COPY contracts/screens/workflow.decision.screen.json ./contracts/screens/workflow.decision.screen.json
COPY src ./src
RUN --mount=type=cache,target=/root/.nuget/packages,sharing=locked \
    dotnet publish src/Hosts/Estr.Migrator/Estr.Migrator.csproj -c Release -o /out -p:UseAppHost=false

FROM ${RUNTIME_IMAGE} AS runtime
LABEL org.opencontainers.image.title="estr-migrator" org.opencontainers.image.source="https://github.com/estr/estr"
WORKDIR /app
COPY --from=build /out ./
COPY deploy/docker/migrate.sh /app/migrate.sh
RUN chmod 0555 /app/migrate.sh
ENV DOTNET_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0
USER app
# With no arguments: apply, then verify. With arguments: they are the Migrator's own command, e.g. `verify` or `create-tenant --code ...`.
# A one-shot job has no long-running probe; its result is its exit code.
ENTRYPOINT ["/app/migrate.sh"]
