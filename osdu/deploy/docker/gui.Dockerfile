# The OSDU Delivery GUI as a container: the built SPA served by unprivileged nginx on port 8080. The API base URL is
# injected at CONTAINER START (not build) by writing /config.json from SQLFLOW_API_BASE_URL, so one image serves
# every environment:
#   SQLFLOW_API_BASE_URL=""                          same-origin (the recommended ingress path-split layout)
#   SQLFLOW_API_BASE_URL="https://api.example.com"   a separate API origin (requires CORS on the control plane)
# The security headers and the Content-Security-Policy are written at the same time, naming that origin, the Entra
# authority (SQLFLOW_ENTRA_AUTHORITY, https://login.microsoftonline.com unless set) and the origins the designs load
# from (SQLFLOW_GUI_DESIGN_ORIGINS); 40-runtime-config.sh beside this file says what the policy allows.
#
# Build from the REPOSITORY ROOT, not from osdu/gui: the OSDU GUI is SQLFlow's GUI with the OSDU Delivery module
# installed, and it compiles the vendored sqlflow/gui sources in place (osdu/gui/vite.config.ts resolves `@/` into
# sqlflow/gui/src), so both trees must be in the context.
#
#   docker build -f osdu/deploy/docker/gui.Dockerfile -t osdu-delivery-gui:latest .

# Each base image is named by its tag and pinned by its digest: a build takes the image the tag named when it was
# pinned, never one the tag was moved to since. Dependabot moves the digests (.github/dependabot.yml).
FROM node:22-alpine@sha256:2dcba0c1231f6aeb65339ab6c76a46f4c1e5f697de5a48243abdcbf50edbc498 AS build
WORKDIR /src
# Dependencies first, so a source-only change reuses the install layer. Every package either tree imports resolves
# from this one install; sqlflow/gui needs no install of its own.
COPY osdu/gui/package.json osdu/gui/package-lock.json ./osdu/gui/
WORKDIR /src/osdu/gui
RUN npm ci
WORKDIR /src
COPY . .
WORKDIR /src/osdu/gui
RUN npm run build
# The entrypoint script must be executable or the base image's entrypoint silently skips it and /config.json is
# never written. The bit is set here, in the root build stage, because COPY --from preserves modes while
# COPY --chmod needs BuildKit, which classic builders (ACR Tasks) do not have. The CR strip keeps the shebang valid
# when the build context comes from a Windows checkout (CRLF would make the kernel look for /bin/sh\r).
RUN sed -i 's/\r$//' /src/osdu/deploy/docker/40-runtime-config.sh \
    && chmod 755 /src/osdu/deploy/docker/40-runtime-config.sh
# The hash of each inline script the built page holds, which the Content-Security-Policy the container writes at start
# allows by name: computed here with SQLFlow's tool, from the file the image serves, so the policy always matches it.
RUN node /src/sqlflow/gui/docker/csp-script-hashes.mjs /src/osdu/gui/dist/index.html > /src/csp-script-hashes
# What nginx puts into the document so a link's card says what the link opens: written with SQLFlow's tool from the pages
# SQLFlow declares and this product's.
RUN node /src/sqlflow/gui/docker/link-previews.mjs /src/osdu/gui/dist/index.html /src/link-previews \
    /src/sqlflow/gui/docker/link-previews.json /src/osdu/deploy/docker/link-previews.json

# nginx's mainline line: 1.27 has had no image since June 2025, so its Alpine packages no longer took their fixes.
FROM nginxinc/nginx-unprivileged:1.31-alpine@sha256:b5047b9b76845eac124358373c6852377c52e4b05834a47647e955dd91cb8f1e AS runtime
# The updates Alpine has published for the base image's packages since it was built, its security fixes among them: a
# fix reaches the image when Alpine ships it, not when the base image is next rebuilt, and CI's scan fails an image that
# still lacks one (CONTRIBUTING.md, Dependencies). nginx itself comes from nginx.org's packages, which the upgrade leaves
# as they are. The base image runs as nginx (uid 101), so the upgrade runs as root and the image goes back to 101.
# The module that runs the script saying what a link opens is in the base image, which loads none: a module is loaded at the
# top of the main configuration.
USER root
RUN apk upgrade --no-cache \
    && sed -i '1i load_module modules/ngx_http_js_module.so;' /etc/nginx/nginx.conf
USER 101
COPY --from=build --chown=nginx:nginx /src/osdu/gui/dist /usr/share/nginx/html
COPY osdu/deploy/docker/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /src/osdu/deploy/docker/40-runtime-config.sh /docker-entrypoint.d/40-runtime-config.sh
COPY --from=build /src/csp-script-hashes /etc/nginx/csp-script-hashes
COPY --from=build /src/link-previews /etc/nginx/link-previews
EXPOSE 8080
