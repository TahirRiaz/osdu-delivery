# The OSDU Delivery MCP server as a container: `osdu-delivery-mcp http`, the streamable HTTP endpoint the control
# plane's chat assistant and any remote MCP client connect to. It is SQLFlow's MCP server composed with the delivery
# module (osdu/hosts/osdu-delivery-mcp): a thin authenticated proxy over the control plane's /api/v1 and the
# documentation compiled into it. It holds NO credentials: it forwards each request's bearer token to the control
# plane, which enforces scopes, and it answers from metadata alone (osdu/docs/reference/guides/mcp.md).
#
# Configuration is environment-only:
#   SQLFLOW_CONTROL_PLANE_URL        base URL of the control plane the tools call (required)
#   SQLFLOW_GUI_URL                  public base URL of the GUI; results carry links into it (a record's page, a
#                                    submission's, a run's). Unset emits root-relative links, which resolve only for
#                                    a client rendering inside the GUI itself
#   SQLFLOW_MCP_HTTP_BIND            listen address (the image sets 0.0.0.0:8080)
#   SQLFLOW_MCP_HTTP_ALLOWED_HOSTS   optional Host-header allowlist; unset disables the check, which is safe here
#                                    because every /mcp request must carry a bearer token
#   SQLFLOW_MCP_LOG                  log filter (optional; default info)
#
# Build from the REPOSITORY ROOT:
#   docker build -f osdu/deploy/docker/mcp.Dockerfile -t osdu-delivery-mcp:latest .

# Both stages run Debian 13 (trixie), the current Debian release: the build stage runs the release the runtime stage
# runs, since a binary linked against a newer glibc than the runtime's does not start, so each tag names trixie rather
# than leaving rust:<version>-slim to name whichever Debian is newest. 1.100 is the Rust CI's
# clippy and tests of the MCP crates run on (the runner image's stable); 1.95 is the oldest that merman, which draws
# render_diagram's diagrams, builds with.
#
# Each base image is named by its tag and pinned by its digest: a build takes the image the tag named when it was
# pinned, never one the tag was moved to since. Dependabot moves the digests (.github/dependabot.yml).
FROM rust:1.100-slim-trixie@sha256:996ea1f6b13cbc7c6af06cca5e109a178aadc9717bfcd58ca64240f9bbc15e7c AS build
WORKDIR /src
# The server compiles its documentation and the key census into the binary through repository-relative paths, so the
# build keeps the repository's shape: SQLFlow's server and language engine with the reference pages they embed, and
# the host crate with the product's reference pages, wiki and census (osdu/docs). The root .dockerignore
# re-includes these documentation trees for this.
COPY sqlflow/tools/ sqlflow/tools/
COPY sqlflow/docs/reference/ sqlflow/docs/reference/
COPY sqlflow/docs/wiki/ sqlflow/docs/wiki/
COPY osdu/hosts/osdu-delivery-mcp/ osdu/hosts/osdu-delivery-mcp/
COPY osdu/docs/ osdu/docs/
# --locked: the build is the one the committed lock file names, which is the one the tests ran against.
RUN cargo build --release --locked --manifest-path osdu/hosts/osdu-delivery-mcp/Cargo.toml

FROM debian:trixie-slim@sha256:8aa5a7bf5a1955bddbe7d74fcdd0b91ab30e74362a8b73af672b0481b35b44a0 AS runtime
# The updates Debian has published for the base image's packages since it was built, its security fixes among them (a
# fix reaches the image when Debian ships it, not when the base image is next rebuilt, and CI's scan fails an image that
# still lacks one: CONTRIBUTING.md, Dependencies), then the TLS trust roots for the outbound rustls connection to the
# control plane.
RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get upgrade -y --no-install-recommends \
    && apt-get install -y --no-install-recommends ca-certificates \
    && rm -rf /var/lib/apt/lists/* \
    && useradd --system --uid 10001 --create-home delivery
COPY --from=build /src/osdu/hosts/osdu-delivery-mcp/target/release/osdu-delivery-mcp /usr/local/bin/osdu-delivery-mcp
ENV SQLFLOW_MCP_HTTP_BIND=0.0.0.0:8080
EXPOSE 8080
USER delivery
ENTRYPOINT ["/usr/local/bin/osdu-delivery-mcp", "http"]
