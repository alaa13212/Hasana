# Each base image is pinned to the digest of the tag beside it. To raise one, resolve the tag's current digest with
# `docker buildx imagetools inspect <image>:<tag> | grep ^Digest` and change it.
FROM node:24.21.0-trixie-slim@sha256:173f125896c3b47ddf056734c7ea789d04595a6a08769a8f78e0df642781fb66 AS node

FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
COPY --from=node /usr/local/bin/node /usr/local/bin/
COPY --from=node /usr/local/lib/node_modules/npm /usr/local/lib/node_modules/npm
RUN ln -s ../lib/node_modules/npm/bin/npm-cli.js /usr/local/bin/npm
RUN apt-get update && apt-get install -y --no-install-recommends python3 && rm -rf /var/lib/apt/lists/* && dotnet workload install wasm-tools
ARG VERSION=0.0.0-dev
ARG PROJECT=Hasana.Server
# How the browser's part is built: with the methods opening Home uses compiled to WebAssembly.
ARG CLIENT=-p:RunAOTCompilation=true
WORKDIR /src
COPY . .
RUN dotnet publish src/$PROJECT -c Release -o /app -p:Version=$VERSION $CLIENT

FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:7307feb1b08419ff3d001b9f0280fbc090f5ec31f8de3caddac5b460e9e284a9
WORKDIR /app
COPY --from=build /app .
COPY --from=build /src/LICENSE /src/THIRD-PARTY-NOTICES.md ./
RUN install -d -o $APP_UID /var/lib/hasana/attachments
ENV Hasana__AttachmentsPath=/var/lib/hasana/attachments
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Hasana.Server.dll"]
