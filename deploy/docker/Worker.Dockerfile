# ESTR Worker host (outbox dispatch, daily audit integrity). Build context is the repository root:  docker build -f deploy/docker/Worker.Dockerfile .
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
    dotnet publish src/Hosts/Estr.Worker/Estr.Worker.csproj -c Release -o /out -p:UseAppHost=false

FROM ${RUNTIME_IMAGE} AS runtime
LABEL org.opencontainers.image.title="estr-worker" org.opencontainers.image.source="https://github.com/estr/estr"
WORKDIR /app
COPY --from=build /out ./
COPY deploy/docker/worker-health.sh /app/worker-health.sh
RUN chmod 0555 /app/worker-health.sh && install -d -o app -g app -m 0750 /var/lib/estr/anchors
ENV DOTNET_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0 \
    DOTNET_gcServer=0 \
    Estr__Worker__PulseDirectory=/tmp/estr-worker \
    ESTR_WORKER_LOOPS="outbox audit-integrity"
USER app
# The worker has no port. Healthy = EVERY loop (outbox, audit integrity) had a successful cycle within its own period + grace; the pulse
# files live on tmpfs and the script prints each loop's state and failing tenants (shown by `docker inspect` under .State.Health.Log).
HEALTHCHECK --interval=10s --timeout=5s --start-period=30s --retries=5 CMD ["/app/worker-health.sh"]
ENTRYPOINT ["dotnet", "Estr.Worker.dll"]
