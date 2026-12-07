FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/ModernCatalogApi/ModernCatalogApi.csproj src/ModernCatalogApi/
RUN dotnet restore src/ModernCatalogApi/ModernCatalogApi.csproj
COPY src/ModernCatalogApi/ src/ModernCatalogApi/
RUN dotnet publish src/ModernCatalogApi/ModernCatalogApi.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "ModernCatalogApi.dll"]
