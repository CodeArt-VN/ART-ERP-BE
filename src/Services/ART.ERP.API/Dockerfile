# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/Shared/ART.ERP.DAL/ART.ERP.DAL.csproj src/Shared/ART.ERP.DAL/
COPY src/Services/ART.ERP.API/ART.ERP.API.csproj src/Services/ART.ERP.API/
RUN dotnet restore src/Services/ART.ERP.API/ART.ERP.API.csproj
COPY src/Shared/ART.ERP.DAL/ src/Shared/ART.ERP.DAL/
COPY src/Services/ART.ERP.API/ src/Services/ART.ERP.API/
COPY src/Services/ART.ERP.API/appsettings.Sample.json src/Services/ART.ERP.API/appsettings.json
RUN dotnet publish src/Services/ART.ERP.API/ART.ERP.API.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app .
COPY src/Services/ART.ERP.API/appsettings.Sample.json ./appsettings.json
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "ART.ERP.API.dll"]
