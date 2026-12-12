# API del asistente. Contexto de build: la carpeta backend/.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Asistente.sln ./
COPY src/Asistente.Api/Asistente.Api.csproj src/Asistente.Api/
COPY tests/Asistente.Tests/Asistente.Tests.csproj tests/Asistente.Tests/
RUN dotnet restore Asistente.sln
COPY . .
RUN dotnet publish src/Asistente.Api/Asistente.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app ./
# Render inyecta PORT en runtime; si no está (local) se usa 8080.
# La URL se arma al arrancar (un ENV se expandiría en el build y ignoraría el PORT real).
USER app
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-8080} exec dotnet Asistente.Api.dll"]
