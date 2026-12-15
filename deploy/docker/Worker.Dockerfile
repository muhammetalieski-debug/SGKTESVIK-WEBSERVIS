# syntax=docker/dockerfile:1
# Doruk.Worker – çok aşamalı derleme. Çalışma imajı root olmayan kullanıcıyla çalışır.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/ src/
RUN dotnet restore src/Doruk.Worker/Doruk.Worker.csproj
RUN dotnet publish src/Doruk.Worker/Doruk.Worker.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:11.0 AS final
WORKDIR /app
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_gcServer=0
COPY --from=build /app ./
USER $APP_UID
ENTRYPOINT ["dotnet", "Doruk.Worker.dll"]
