# FishFeeder: one container with the API and the built React client.

# 1. Build the React client.
FROM node:22-alpine AS client
WORKDIR /client
COPY Client/package.json Client/package-lock.json ./
RUN npm ci
COPY Client/ ./
RUN npm run build

# 2. Publish the API.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS server
WORKDIR /src
COPY Server/Directory.Build.props ./
COPY Server/Api/Api.csproj Api/
COPY Server/Service/Service.csproj Service/
COPY Server/DataAccess/DataAccess.csproj DataAccess/
RUN dotnet restore Api/Api.csproj
COPY Server/Api/ Api/
COPY Server/Service/ Service/
COPY Server/DataAccess/ DataAccess/
RUN dotnet publish Api/Api.csproj -c Release --no-restore -o /app

# 3. Run it. The API serves the client from wwwroot, so the browser only talks to one address.
FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=server /app ./
COPY --from=client /client/dist ./wwwroot
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Api.dll"]
