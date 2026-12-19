# The OSDU Delivery control plane as a container: the warm, always-on API the GUI, the CLI and any external
# scheduler call. A trigger is a sub-second authenticated call; nothing is provisioned per run, so this image runs
# as a long-lived service (Azure Container Apps, App Service, Kubernetes, or plain Docker), not booted per execution.
#
# The image publishes osdu/hosts/SqlFlow.Delivery.ControlPlane.Host: SQLFlow's control plane composed with the OSDU
# Delivery module (its endpoints, background services and branding).
#
# Build from the REPOSITORY ROOT. The context must span the whole repository: the host references both osdu/src and
# sqlflow/src, and central package management lives in osdu/ and sqlflow/.
#
#   docker build -f osdu/deploy/docker/control-plane.Dockerfile -t osdu-delivery-control-plane:latest .

# Each base image is named by its tag and pinned by its digest: a build takes the image the tag named when it was
# pinned, never one the tag was moved to since. Dependabot moves the digests (.github/dependabot.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS build
WORKDIR /src
COPY . .
# Framework-dependent publish (run via `dotnet <dll>`, no native apphost). Building inside the linux SDK image
# restores the linux-x64 native assets the engine carries (LibGit2Sharp, for SHA-pinned git materialization), so
# they ship in the publish output under runtimes/linux-x64.
RUN dotnet publish osdu/hosts/SqlFlow.Delivery.ControlPlane.Host/SqlFlow.Delivery.ControlPlane.Host.csproj \
    -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4 AS runtime
# The updates Ubuntu has published for the base image's packages since it was built, its security fixes among them: a
# fix reaches the image when Ubuntu ships it, not when the base image is next rebuilt, and CI's scan fails an image that
# still lacks one (CONTRIBUTING.md, Dependencies).
RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get upgrade -y --no-install-recommends \
    && rm -rf /var/lib/apt/lists/*
# LibGit2Sharp's bundled native git takes OpenSSL for HTTPS remotes from the runtime image, which carries it for .NET itself
# (libssl3t64 on Ubuntu 24.04).
WORKDIR /app
COPY --from=build /app .
# Listen on 8080 (the unprivileged port the .NET container images default to) and run as the image's non-root user.
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "SqlFlow.Delivery.ControlPlane.Host.dll"]
