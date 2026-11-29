# Backend image for container hosts (Render, Azure App Service, a VPS). Build context: the backend folder.
#   docker build -t ecommerce-api backend
#   docker run -p 8080:8080 --env-file api.env ecommerce-api
# Non-secret defaults come from appsettings.Example.json (copied to appsettings.json in the image: sandbox URLs,
# token lifetime, rate limits...). Secrets and per-deployment values come from environment variables
# (ConnectionStrings__DefaultConnection, Jwt__Key, ...): see docs/deploy-free.md.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend.csproj ./
RUN dotnet restore backend.csproj
COPY . ./
RUN dotnet publish backend.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app ./
COPY appsettings.Example.json ./appsettings.json
# Production: Swagger off, HSTS on, development seeders off.
# Forwarded headers: the host's proxy terminates HTTPS and sends X-Forwarded-For / X-Forwarded-Proto.
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true
USER app
EXPOSE 8080
# Hosts such as Render pass the port to listen on in PORT; default 8080.
CMD ["sh", "-c", "ASPNETCORE_HTTP_PORTS=${PORT:-8080} exec dotnet backend.dll"]
