# syntax=docker/dockerfile:1
# docker build --build-arg SERVICE=CA.MasterData -t ca-masterdata .
ARG SERVICE=CA.MasterData

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG SERVICE
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY src/Shared/CA.DAL/CA.DAL.csproj src/Shared/CA.DAL/
COPY src/Shared/CA.Monitor/CA.Monitor.csproj src/Shared/CA.Monitor/
COPY src/Shared/CA.Auth/CA.Auth.csproj src/Shared/CA.Auth/
COPY src/Services/${SERVICE}/${SERVICE}.csproj src/Services/${SERVICE}/
RUN dotnet restore src/Services/${SERVICE}/${SERVICE}.csproj
COPY src/Shared/CA.DAL/ src/Shared/CA.DAL/
COPY src/Shared/CA.Monitor/ src/Shared/CA.Monitor/
COPY src/Shared/CA.Auth/ src/Shared/CA.Auth/
COPY src/Services/${SERVICE}/ src/Services/${SERVICE}/
RUN if [ -f src/Services/${SERVICE}/appsettings.Sample.json ]; then \
      cp src/Services/${SERVICE}/appsettings.Sample.json src/Services/${SERVICE}/appsettings.json; \
    fi
RUN dotnet publish src/Services/${SERVICE}/${SERVICE}.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
ARG SERVICE
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
ENV DOTNET_EnableDiagnostics=0
ENV APP_DLL=${SERVICE}.dll
EXPOSE 8080
RUN mkdir -p /app/logs && chown $APP_UID /app/logs
USER $APP_UID
ENTRYPOINT ["sh", "-c", "exec dotnet \"$APP_DLL\""]
