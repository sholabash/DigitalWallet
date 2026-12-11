# Multi-stage build: compile with the big SDK image, run on the small runtime image.

# ---- Stage 1: build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy only project files first and restore. Docker caches this layer, so packages
# are downloaded again only when a .csproj changes - much faster rebuilds.
COPY global.json Directory.Build.props ./
COPY src/DigitalWallet.Domain/DigitalWallet.Domain.csproj src/DigitalWallet.Domain/
COPY src/DigitalWallet.Application/DigitalWallet.Application.csproj src/DigitalWallet.Application/
COPY src/DigitalWallet.Infrastructure/DigitalWallet.Infrastructure.csproj src/DigitalWallet.Infrastructure/
COPY src/DigitalWallet.Api/DigitalWallet.Api.csproj src/DigitalWallet.Api/
RUN dotnet restore src/DigitalWallet.Api/DigitalWallet.Api.csproj

# Now copy the source code and publish a Release build.
COPY src/ src/
RUN dotnet publish src/DigitalWallet.Api/DigitalWallet.Api.csproj -c Release -o /app --no-restore

# ---- Stage 2: run ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

# Run as the built-in non-root user: if the app is ever hacked, the attacker is not root.
USER $APP_UID
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

# Hosts like Render pass the port in $PORT; locally (docker compose) it's 8080.
ENTRYPOINT ["sh", "-c", "ASPNETCORE_HTTP_PORTS=${PORT:-8080} exec dotnet DigitalWallet.Api.dll"]
