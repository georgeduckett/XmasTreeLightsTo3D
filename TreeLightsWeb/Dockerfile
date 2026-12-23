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
COPY TreeLightsWeb/TreeLightsWeb.csproj TreeLightsWeb/
COPY WLEDInterface/WLEDInterface.csproj WLEDInterface/
COPY WLEDClientWebHosting/WLEDClientWebHosting.csproj WLEDClientWebHosting/
RUN dotnet restore "TreeLightsWeb/TreeLightsWeb.csproj" -r linux-x64
COPY . .

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "TreeLightsWeb/TreeLightsWeb.csproj" -c $BUILD_CONFIGURATION -r linux-x64 --self-contained false --no-restore -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
# The app saves its settings, coordinates and captured images under wwwroot, so the (non-root) app user needs to be able to write there
RUN mkdir -p wwwroot/Config wwwroot/CapturedImages \
    && chown -R app:app wwwroot/Config wwwroot/CapturedImages
USER app
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
    CMD curl -fsS http://localhost:8080/healthz || exit 1
ENTRYPOINT ["dotnet", "TreeLightsWeb.dll"]
