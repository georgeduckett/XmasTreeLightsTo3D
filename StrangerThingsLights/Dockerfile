# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
# curl is for the HEALTHCHECK below
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
EXPOSE 8080

# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
# Restore first, from just the project files, so the NuGet packages are cached until a project file changes
COPY StrangerThingsLights/StrangerThingsLights.csproj StrangerThingsLights/
COPY WLEDInterface/WLEDInterface.csproj WLEDInterface/
COPY WLEDClientWebHosting/WLEDClientWebHosting.csproj WLEDClientWebHosting/
RUN dotnet restore "StrangerThingsLights/StrangerThingsLights.csproj"
COPY . .

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "StrangerThingsLights/StrangerThingsLights.csproj" -c $BUILD_CONFIGURATION --no-restore -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
USER app
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
    CMD curl -fsS http://localhost:8080/healthz || exit 1
ENTRYPOINT ["dotnet", "StrangerThingsLights.dll"]
