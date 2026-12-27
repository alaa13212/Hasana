FROM node:24.21.0-trixie-slim AS node

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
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

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app .
COPY --from=build /src/LICENSE /src/THIRD-PARTY-NOTICES.md ./
RUN install -d -o $APP_UID /var/lib/hasana/attachments
ENV Hasana__AttachmentsPath=/var/lib/hasana/attachments
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Hasana.Server.dll"]
