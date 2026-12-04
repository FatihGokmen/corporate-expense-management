# Build context: repository root (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, from project files only, so the layer is reused while only source code changes.
COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/BuildingBlocks/BuildingBlocks.Domain/BuildingBlocks.Domain.csproj src/BuildingBlocks/BuildingBlocks.Domain/
COPY src/BuildingBlocks/BuildingBlocks.Application/BuildingBlocks.Application.csproj src/BuildingBlocks/BuildingBlocks.Application/
COPY src/BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj src/BuildingBlocks/BuildingBlocks.Infrastructure/
COPY src/BuildingBlocks/BuildingBlocks.Web/BuildingBlocks.Web.csproj src/BuildingBlocks/BuildingBlocks.Web/
COPY src/Contracts/Expense.IntegrationEvents/Expense.IntegrationEvents.csproj src/Contracts/Expense.IntegrationEvents/
COPY src/Services/Expense/Expense.Domain/Expense.Domain.csproj src/Services/Expense/Expense.Domain/
COPY src/Services/Expense/Expense.Application/Expense.Application.csproj src/Services/Expense/Expense.Application/
COPY src/Services/Expense/Expense.Infrastructure/Expense.Infrastructure.csproj src/Services/Expense/Expense.Infrastructure/
COPY src/Services/Expense/Expense.Api/Expense.Api.csproj src/Services/Expense/Expense.Api/
RUN dotnet restore src/Services/Expense/Expense.Api/Expense.Api.csproj

COPY src/BuildingBlocks/ src/BuildingBlocks/
COPY src/Contracts/ src/Contracts/
COPY src/Services/Expense/ src/Services/Expense/
RUN dotnet publish src/Services/Expense/Expense.Api/Expense.Api.csproj -c Release -o /app/publish --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
# curl is only used by the container health check.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "Expense.Api.dll"]
