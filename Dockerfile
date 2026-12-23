# PropertyPro API for container hosts (Render Free: 0.1 CPU / 512 MB). The Oracle server does not use this file.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app
COPY src/ src/
# ReadyToRun = precompiled code: much faster cold start on a small CPU share.
RUN dotnet publish src/PropertyPro.Api -c Release -r linux-x64 --self-contained false -p:PublishReadyToRun=true -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_HTTP_PORTS=10000 DOTNET_gcServer=0 DOTNET_GCConserveMemory=5
EXPOSE 10000
USER $APP_UID
ENTRYPOINT ["dotnet", "PropertyPro.Api.dll"]
