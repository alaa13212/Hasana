FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG VERSION=0.0.0-dev
WORKDIR /src
COPY . .
RUN dotnet publish src/Hasana.Server -c Release -o /app -p:Version=$VERSION

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Hasana.Server.dll"]
