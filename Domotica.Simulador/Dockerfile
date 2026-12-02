# Simulador de Zigbee2MQTT y herramienta de medición (sin hardware Zigbee)
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /src
COPY ["Domotica.Simulador/Domotica.Simulador.csproj", "Domotica.Simulador/"]
RUN dotnet restore "Domotica.Simulador/Domotica.Simulador.csproj"
COPY Domotica.Simulador/ Domotica.Simulador/
RUN dotnet publish "Domotica.Simulador/Domotica.Simulador.csproj" -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Domotica.Simulador.dll"]
CMD ["simular"]
