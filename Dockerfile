# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props ClienteScore.slnx ./
COPY src/ClienteScore.Domain/ClienteScore.Domain.csproj src/ClienteScore.Domain/
COPY src/ClienteScore.Application/ClienteScore.Application.csproj src/ClienteScore.Application/
COPY src/ClienteScore.Infrastructure/ClienteScore.Infrastructure.csproj src/ClienteScore.Infrastructure/
COPY src/ClienteScore.Api/ClienteScore.Api.csproj src/ClienteScore.Api/
RUN dotnet restore src/ClienteScore.Api/ClienteScore.Api.csproj

COPY src/ src/
RUN dotnet publish src/ClienteScore.Api/ClienteScore.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app .
USER app
ENTRYPOINT ["dotnet", "ClienteScore.Api.dll"]
