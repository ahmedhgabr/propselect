FROM node:22-slim AS web
WORKDIR /web
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend .
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /repo
COPY backend/src src
RUN dotnet publish src/PropSelect.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /app .
COPY --from=web /web/dist wwwroot
# A new volume takes over the owner of the folder it covers, so the app may write its keys there.
RUN mkdir /keys && chown app /keys && chmod 700 /keys
USER app
ENTRYPOINT ["dotnet", "PropSelect.Api.dll"]
