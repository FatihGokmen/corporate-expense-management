# Build context is the repository root: docker build -f src/Services/Notification/Notification.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project files first, so the restore layer is cached until a dependency changes.
COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/BuildingBlocks/BuildingBlocks.Domain/BuildingBlocks.Domain.csproj src/BuildingBlocks/BuildingBlocks.Domain/
COPY src/BuildingBlocks/BuildingBlocks.Application/BuildingBlocks.Application.csproj src/BuildingBlocks/BuildingBlocks.Application/
COPY src/BuildingBlocks/BuildingBlocks.Infrastructure/BuildingBlocks.Infrastructure.csproj src/BuildingBlocks/BuildingBlocks.Infrastructure/
COPY src/BuildingBlocks/BuildingBlocks.Web/BuildingBlocks.Web.csproj src/BuildingBlocks/BuildingBlocks.Web/
COPY src/Contracts/Expense.IntegrationEvents/Expense.IntegrationEvents.csproj src/Contracts/Expense.IntegrationEvents/
COPY src/Services/Notification/Notification.Domain/Notification.Domain.csproj src/Services/Notification/Notification.Domain/
COPY src/Services/Notification/Notification.Application/Notification.Application.csproj src/Services/Notification/Notification.Application/
COPY src/Services/Notification/Notification.Infrastructure/Notification.Infrastructure.csproj src/Services/Notification/Notification.Infrastructure/
COPY src/Services/Notification/Notification.Api/Notification.Api.csproj src/Services/Notification/Notification.Api/
RUN dotnet restore src/Services/Notification/Notification.Api/Notification.Api.csproj

COPY src/ src/
RUN dotnet publish src/Services/Notification/Notification.Api/Notification.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Notification.Api.dll"]
