# The site: Angular's server render and the browser bundle, as one Node process.
#
# DEPLOYMENT.md §2: the site and the API share one origin behind the reverse proxy, which sends
# /api/ and /media/ to the API and everything else here. The server render reaches the API
# directly on FOLIO_API_ORIGIN - inside the host's network, never through the internet.
#
# Two stages, like the API's image: the build needs the whole toolchain and node_modules; the
# runtime needs the built output and nothing that compiles.

# ---------------------------------------------------------------------------------------------
FROM node:22-bookworm-slim AS build
WORKDIR /src

# The manifests first, installed on their own: editing a component does not re-download the
# package graph, which is most of the build time.
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund

COPY . .
RUN npx ng build --configuration production

# ---------------------------------------------------------------------------------------------
FROM node:22-bookworm-slim AS runtime
WORKDIR /app

ENV NODE_ENV=production \
    PORT=4000

# The server bundle carries its own dependencies; the built output is the whole application.
COPY --from=build --chown=node:node /src/dist/folio-app ./dist/folio-app

EXPOSE 4000

# Non-root: the node image provides this user, and nothing here writes anywhere.
USER node

CMD ["node", "dist/folio-app/server/server.mjs"]
