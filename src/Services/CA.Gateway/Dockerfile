# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY src/Shared/CA.Monitor/CA.Monitor.csproj src/Shared/CA.Monitor/
COPY src/Services/CA.Gateway/CA.Gateway.csproj src/Services/CA.Gateway/
RUN dotnet restore src/Services/CA.Gateway/CA.Gateway.csproj
COPY src/Shared/CA.Monitor/ src/Shared/CA.Monitor/
COPY src/Services/CA.Gateway/ src/Services/CA.Gateway/
RUN dotnet publish src/Services/CA.Gateway/CA.Gateway.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app .
COPY src/Services/CA.Gateway/appsettings.Sample.json ./appsettings.json
COPY artifacts/openapi/openapi.json ./openapi.json
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "CA.Gateway.dll"]
