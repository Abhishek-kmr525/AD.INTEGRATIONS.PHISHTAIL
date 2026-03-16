FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY AD.INTEGRATIONS.PHISHTAIL.csproj ./
RUN dotnet restore AD.INTEGRATIONS.PHISHTAIL.csproj

COPY . ./
RUN dotnet publish AD.INTEGRATIONS.PHISHTAIL.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:8.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish ./
RUN mkdir -p /app/output

ENTRYPOINT ["dotnet", "AD.INTEGRATIONS.PHISHTAIL.dll"]
