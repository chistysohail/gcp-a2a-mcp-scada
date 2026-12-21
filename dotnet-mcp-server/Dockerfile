# Stage 1: Build and publish .NET 10 SCADA MCP Server
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ScadaMcpServer.csproj ./
RUN dotnet restore ScadaMcpServer.csproj

COPY Program.cs ./
RUN dotnet publish ScadaMcpServer.csproj -c Release -o /app/publish --no-restore

# Stage 2: Minimal ASP.NET Core runtime image
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish ./

ENV ASPNETCORE_URLS=http://+:5080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 5080

USER $APP_UID
ENTRYPOINT ["dotnet", "ScadaMcpServer.dll"]
