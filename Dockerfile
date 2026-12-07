FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["Tawasol.API/Tawasol.API.csproj", "Tawasol.API/"]
COPY ["Tawasol.Infrastructure/Tawasol.Infrastructure.csproj", "Tawasol.Infrastructure/"]
COPY ["Tawasol.Application/Tawasol.Application.csproj", "Tawasol.Application/"]
COPY ["Tawasol.Domain/Tawasol.Domain.csproj", "Tawasol.Domain/"]
RUN dotnet restore "Tawasol.API/Tawasol.API.csproj"
COPY . .
RUN touch .dockerignore
RUN dotnet publish "Tawasol.API/Tawasol.API.csproj" -c Release -o /app/publish /p:UseAppHost=false
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080 ASPNETCORE_ENVIRONMENT=Production DOTNET_EnableDiagnostics=0
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Tawasol.API.dll"]