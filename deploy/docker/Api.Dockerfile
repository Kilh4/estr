# ESTR API host. Build context is the repository root:  docker build -f deploy/docker/Api.Dockerfile .
# Base images are pinned by digest (the tag is for people). To move them, pull the new tag, copy the digest from
# `docker image inspect <image> --format '{{index .RepoDigests 0}}'`, change it here and in the other two Dockerfiles, and rebuild.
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
# Restore and publish in one step with a NuGet cache mount; warnings stay errors exactly as in CI.
RUN --mount=type=cache,target=/root/.nuget/packages,sharing=locked \
    dotnet publish src/Hosts/Estr.Api/Estr.Api.csproj -c Release -o /out -p:UseAppHost=false

FROM ${RUNTIME_IMAGE} AS runtime
LABEL org.opencontainers.image.title="estr-api" org.opencontainers.image.source="https://github.com/estr/estr"
WORKDIR /app
COPY --from=build /out ./
# Read-only root filesystem at run time: the only writable places are the tmpfs and the mounted volumes.
RUN install -d -o app -g app -m 0750 /var/lib/estr/anchors
# appsettings.json sets "Urls" for the developer machine; the environment variable of the same name wins and the base image's HTTP_PORTS is cleared so Kestrel has one source.
ENV Urls=http://+:8080 \
    ASPNETCORE_HTTP_PORTS= \
    DOTNET_ENVIRONMENT=Production \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0 \
    DOTNET_gcServer=0
USER app
EXPOSE 8080
# Ready = the process answers and PostgreSQL answers (/health/ready runs SELECT 1). No curl in the image: bash opens the socket.
HEALTHCHECK --interval=10s --timeout=5s --start-period=20s --retries=5 \
  CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health/ready HTTP/1.0\r\nHost: localhost\r\n\r\n' >&3 && head -n1 <&3 | grep -q ' 200 '"]
ENTRYPOINT ["dotnet", "Estr.Api.dll"]
