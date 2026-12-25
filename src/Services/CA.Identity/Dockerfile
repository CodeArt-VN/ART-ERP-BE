# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/Shared/ART.ERP.DAL/ART.ERP.DAL.csproj src/Shared/ART.ERP.DAL/
COPY src/Shared/CA.Monitor/CA.Monitor.csproj src/Shared/CA.Monitor/
COPY src/Services/CA.Identity/CA.Identity.csproj src/Services/CA.Identity/
RUN dotnet restore src/Services/CA.Identity/CA.Identity.csproj
COPY src/Shared/ART.ERP.DAL/ src/Shared/ART.ERP.DAL/
COPY src/Shared/CA.Monitor/ src/Shared/CA.Monitor/
COPY src/Services/CA.Identity/ src/Services/CA.Identity/
COPY src/Services/CA.Identity/appsettings.Sample.json src/Services/CA.Identity/appsettings.json
RUN dotnet publish src/Services/CA.Identity/CA.Identity.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app .
COPY src/Services/CA.Identity/appsettings.Sample.json ./appsettings.json
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "CA.Identity.dll"]
