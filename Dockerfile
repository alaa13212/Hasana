FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG VERSION=0.0.0-dev
WORKDIR /src
COPY . .
RUN dotnet publish src/Hasana.Server -c Release -o /app -p:Version=$VERSION

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app .
COPY --from=build /src/LICENSE /src/THIRD-PARTY-NOTICES.md ./
RUN install -d -o $APP_UID /var/lib/hasana/attachments
ENV Hasana__AttachmentsPath=/var/lib/hasana/attachments
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Hasana.Server.dll"]
