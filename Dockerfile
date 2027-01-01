# syntax=docker/dockerfile:1
# Build:  docker build --target api -t arily-api .
#         docker build --target migrator -t arily-migrator .

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY . .
# appsettings.secrets.json bị gitignore/dockerignore nhưng csproj khai báo Content: tạo file rỗng, secret thật đi qua biến môi trường.
RUN for p in src/Arily.HttpApi.Host src/Arily.DbMigrator; do [ -f "$p/appsettings.secrets.json" ] || echo '{}' > "$p/appsettings.secrets.json"; done \
 && dotnet publish src/Arily.HttpApi.Host/Arily.HttpApi.Host.csproj -c Release -o /out/api /p:UseAppHost=false \
 && dotnet publish src/Arily.DbMigrator/Arily.DbMigrator.csproj -c Release -o /out/migrator /p:UseAppHost=false

# Mỗi image chạy bằng user `app` (không phải root), có sẵn trong image aspnet 9.
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS api
WORKDIR /app
COPY --from=build --chown=app:app /out/api .
RUN mkdir -p /app/Logs && chown app:app /app/Logs
USER app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
# Image aspnet không có curl: kiểm tra cổng TCP bằng bash.
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s --retries=10 \
  CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/8080' || exit 1
ENTRYPOINT ["dotnet", "Arily.HttpApi.Host.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS migrator
WORKDIR /app
COPY --from=build --chown=app:app /out/migrator .
RUN mkdir -p /app/Logs && chown app:app /app/Logs
USER app
ENV DOTNET_ENVIRONMENT=Production
ENTRYPOINT ["dotnet", "Arily.DbMigrator.dll"]
