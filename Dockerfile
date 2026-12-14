# syntax=docker/dockerfile:1

# 1) Build the Angular client (outputs to ../server/StoreChain.Dashboards.Api/wwwroot)
FROM node:24-alpine AS client
WORKDIR /src/client
COPY client/package.json client/package-lock.json ./
RUN npm ci
COPY client/ ./
RUN npm run build -- --configuration production

# 2) Build the .NET API
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS api
WORKDIR /src/server/StoreChain.Dashboards.Api
COPY server/StoreChain.Dashboards.Api/StoreChain.Dashboards.Api.csproj ./
RUN dotnet restore
COPY server/StoreChain.Dashboards.Api/ ./
RUN dotnet publish -c Release -o /app/publish --no-restore

# 3) Runtime
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app
COPY --from=api /app/publish ./
COPY --from=client /src/server/StoreChain.Dashboards.Api/wwwroot ./wwwroot
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "StoreChain.Dashboards.Api.dll"]
