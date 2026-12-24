FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

COPY Directory.Build.props global.json ./
COPY src/XuongSo.Api/XuongSo.Api.csproj src/XuongSo.Api/
COPY src/XuongSo.Infrastructure/XuongSo.Infrastructure.csproj src/XuongSo.Infrastructure/
COPY src/XuongSo.Domain/XuongSo.Domain.csproj src/XuongSo.Domain/
RUN dotnet restore src/XuongSo.Api/XuongSo.Api.csproj

COPY src/ src/
RUN dotnet publish src/XuongSo.Api/XuongSo.Api.csproj \
    --configuration Release --output /publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends fonts-crosextra-carlito libfontconfig1 \
    && rm -rf /var/lib/apt/lists/*
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /publish/ ./
USER $APP_UID
ENTRYPOINT ["dotnet", "XuongSo.Api.dll"]
