FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/StranglerProxy/StranglerProxy.csproj src/StranglerProxy/
RUN dotnet restore src/StranglerProxy/StranglerProxy.csproj
COPY src/StranglerProxy/ src/StranglerProxy/
RUN dotnet publish src/StranglerProxy/StranglerProxy.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "StranglerProxy.dll"]
