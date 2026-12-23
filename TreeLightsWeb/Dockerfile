# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy only project files first for better layer caching
COPY ["TreeLightsWeb/TreeLightsWeb.csproj", "TreeLightsWeb/"]
COPY ["WLEDClientWebHosting/WLEDClientWebHosting.csproj", "WLEDClientWebHosting/"]
COPY ["WLEDInterface/WLEDInterface.csproj", "WLEDInterface/"]
RUN dotnet restore "TreeLightsWeb/TreeLightsWeb.csproj"

# Copy the rest of the source
COPY . .

# Publish
RUN dotnet publish "TreeLightsWeb/TreeLightsWeb.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final

WORKDIR /app

# Copy published app
COPY --from=build /app/publish .

# Install OpenCvSharp native libraries from the NuGet package cache
# (dotnet publish doesn't copy runtime NuGet assets to output by default)
COPY --from=build /root/.nuget/packages/opencvsharp4_.runtime.ubuntu.20.04-x64/4.10.0.20240616/runtimes/ubuntu.20.04-x64/native/*.so /usr/lib/
RUN ldconfig

# Security: run as non-root
RUN chown -R app:app /app
USER app

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
  CMD wget --no-verbose --tries=1 --spider http://localhost:8080/ || exit 1

ENTRYPOINT ["dotnet", "TreeLightsWeb.dll"]
