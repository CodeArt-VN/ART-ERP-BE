# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY src/Shared/CA.DAL/CA.DAL.csproj src/Shared/CA.DAL/
COPY src/Shared/CA.Monitor/CA.Monitor.csproj src/Shared/CA.Monitor/
COPY src/Shared/CA.Auth/CA.Auth.csproj src/Shared/CA.Auth/
COPY src/Services/CA.PM/CA.PM.csproj src/Services/CA.PM/
RUN dotnet restore src/Services/CA.PM/CA.PM.csproj
COPY src/Shared/CA.DAL/ src/Shared/CA.DAL/
COPY src/Shared/CA.Monitor/ src/Shared/CA.Monitor/
COPY src/Shared/CA.Auth/ src/Shared/CA.Auth/
COPY src/Services/CA.PM/ src/Services/CA.PM/
COPY src/Services/CA.PM/appsettings.Sample.json src/Services/CA.PM/appsettings.json
RUN dotnet publish src/Services/CA.PM/CA.PM.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
ENV DOTNET_EnableDiagnostics=0
EXPOSE 8080
RUN mkdir -p /app/logs && chown $APP_UID /app/logs
USER $APP_UID
ENTRYPOINT ["dotnet", "CA.PM.dll"]
