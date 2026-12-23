# One image for the whole app: the React website is built, then served by the API.

# ---- Stage 1: build the website ----
FROM node:22-alpine AS web
WORKDIR /web
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

# ---- Stage 2: build the API ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY backend/ ./
RUN dotnet publish src/EnterpriseFlow.Api/EnterpriseFlow.Api.csproj -c Release -o /app

# ---- Stage 3: the final, small image (no SDK, no Node, no source code) ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /web/dist ./wwwroot
# Run as a normal user, never as root.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "EnterpriseFlow.Api.dll"]