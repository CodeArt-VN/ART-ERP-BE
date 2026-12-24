# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/Services/ART.ERP.Gateway/ART.ERP.Gateway.csproj src/Services/ART.ERP.Gateway/
RUN dotnet restore src/Services/ART.ERP.Gateway/ART.ERP.Gateway.csproj
COPY src/Services/ART.ERP.Gateway/ src/Services/ART.ERP.Gateway/
RUN dotnet publish src/Services/ART.ERP.Gateway/ART.ERP.Gateway.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app .
COPY src/Services/ART.ERP.Gateway/appsettings.Sample.json ./appsettings.json
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "ART.ERP.Gateway.dll"]
