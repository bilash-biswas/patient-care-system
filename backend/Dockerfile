# Build Stage (expects repo root build context so src/BuildingBlocks & src/Modules are available)
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /repo

COPY . .
RUN dotnet restore "backend/PatientManagementSystem.csproj"
RUN dotnet publish "backend/PatientManagementSystem.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Final Runtime Stage
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

EXPOSE 8080
EXPOSE 8081

ENTRYPOINT ["dotnet", "PatientManagementSystem.dll"]
