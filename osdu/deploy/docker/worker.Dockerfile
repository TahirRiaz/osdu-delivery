# An OSDU Delivery compute node as a container: the pull-based drain loop that polls the control plane's dispatcher
# for work, with the OSDU Delivery module installed so it can execute every OSDU flow kind (delivery, retrieval,
# cache, assertion, dimension and inventory) as well as SQLFlow's own.
#
# The image publishes osdu/hosts/SqlFlow.Delivery.Worker.Host. The run's definition, its YAML and its trace travel
# over the node protocol. It needs OUTBOUND HTTPS to the control plane, OUTBOUND SQL to the catalog database (for the
# `osdu` schema alone) and to the ingestion database its flows read, outbound git to the repository remotes (for
# SHA-pinned runs without a snapshot), and outbound HTTPS to the OSDU endpoint; it exposes nothing, so it never sits
# behind an ingress. Scale it on the control plane's replica target (osdu/deploy/k8s for the KEDA setup), not on
# traffic.
#
# Configuration is environment-only, matching the node's "credentials live on the node" model:
#   SQLFLOW_URL                   the control plane's URL (required)
#   SQLFLOW_TOKEN                 the node credential: a token minted with the 'node' scope, or a ${env:...} /
#                                 ${keyvault:...} reference to one (required)
#   SQLFLOW_CATALOG_DB            the catalog database's connection, which the ledger in the `osdu` schema is read
#                                 and written through (required: without it the node refuses to start)
#   SQLFLOW_WORKER_POOL           comma-separated pools this node serves (optional; empty = untargeted runs only)
#   SQLFLOW_WORKER_POLL_SECONDS   queue poll cadence (optional)
#   SQLFLOW_WORKER_DRAIN_SECONDS  how long a stopping node finishes what it holds (optional)
#   SQLFLOW_GIT_TOKEN             token for private git remotes (optional)
#   plus every ${env:...} reference the flows themselves use (the ingestion database connection, the OSDU
#   credentials).
#
# Build from the REPOSITORY ROOT (the context must span osdu/ and sqlflow/):
#
#   docker build -f osdu/deploy/docker/worker.Dockerfile -t osdu-delivery-worker:latest .

# Each base image is named by its tag and pinned by its digest: a build takes the image the tag named when it was
# pinned, never one the tag was moved to since. Dependabot moves the digests (.github/dependabot.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:aff8e56307cc2389d1b07d60a2d9512402361d445be6e24630e1edf89ae50bcd AS build
WORKDIR /src
COPY . .
# Framework-dependent publish; building inside the linux SDK image restores the linux-x64 native assets the engine
# carries (LibGit2Sharp for materialization), so they ship under runtimes/linux-x64.
RUN dotnet publish osdu/hosts/SqlFlow.Delivery.Worker.Host/SqlFlow.Delivery.Worker.Host.csproj \
    -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0@sha256:521b9fe16b7ddb58d74c6b8c2a9a5cce1c1b75cfa9a76a51086a88362a10f4d8 AS runtime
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
COPY osdu/deploy/docker/worker-entrypoint.sh /worker-entrypoint.sh
# The CR strip keeps the shebang valid when the build context comes from a Windows checkout (CRLF would make the
# kernel look for /bin/sh\r and fail the container with "no such file or directory").
RUN sed -i 's/\r$//' /worker-entrypoint.sh && chmod +x /worker-entrypoint.sh
ENV DOTNET_RUNNING_IN_CONTAINER=true
USER $APP_UID
ENTRYPOINT ["/worker-entrypoint.sh"]
