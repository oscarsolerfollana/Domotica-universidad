# Sistema domótico con Zigbee, MQTT y .NET

Trabajo Fin de Título (Bàtxelor en Informática, UNIPRO). Sistema domótico local que integra sensores y
actuadores Zigbee a través de Zigbee2MQTT y Mosquitto, con una API en ASP.NET Core, un motor de reglas
y una interfaz web en Blazor WebAssembly con actualización en tiempo real (SignalR).

```
Sensores Zigbee ──► Zigbee2MQTT ──► Mosquitto (MQTT) ──► Domotica.API ──► SignalR ──► Navegador (Blazor)
                    (o el simulador)                       │  SQLite, motor de reglas, histórico
                                                           └─► MediaMTX (cámaras ONVIF/RTSP)
```

## Proyectos

| Carpeta | Contenido |
|---|---|
| `Domotica.API` | API REST, hub SignalR `/sensorhub`, cliente MQTT, motor de reglas, histórico, cámaras y seguridad |
| `Domotica.Frontend` | Interfaz web (Blazor WebAssembly) servida por nginx |
| `Domotica.Shared` | Modelos compartidos entre la API y la interfaz |
| `Domotica.Tests` | Pruebas unitarias y de integración (xUnit) |
| `Domotica.Simulador` | Simulador de Zigbee2MQTT y herramienta de medición de latencia y recuperación |

## Puesta en marcha sin hardware (recomendada para evaluar)

Requisitos: Docker con Docker Compose v2.

```bash
cp .env.example .env                                 # y cambia las contraseñas
cp mediamtx/mediamtx.example.yml mediamtx/mediamtx.yml
docker compose --profile simulador up -d --build
```

Abre <http://localhost> (o el puerto `WEB_PORT` del `.env`). La primera vez la aplicación pide crear la
cuenta de administrador; después se pueden añadir residentes desde **Cuenta**.

El simulador publica en el bróker los mismos mensajes que Zigbee2MQTT para cinco dispositivos: una puerta,
un sensor de temperatura y humedad, un sensor de presencia, un enchufe con medida de consumo y una sonda
para las mediciones. Cambian solos cada pocos segundos, el enchufe responde a las órdenes de la web y, al
abrir el emparejamiento desde **Administración → Dispositivos**, se «une» un detector de fugas de agua.

## Puesta en marcha con dispositivos reales

Con un coordinador Zigbee USB (por ejemplo Sonoff ZBDongle-P) conectado a un equipo Linux:

```bash
ZIGBEE_ADAPTER=/dev/ttyUSB0 docker compose --profile zigbee up -d --build
```

No arranques a la vez los perfiles `zigbee` y `simulador`.

## Pruebas automáticas

```bash
dotnet test Domotica.Tests
dotnet test Domotica.Tests --settings Domotica.Tests/coverage.runsettings --collect "XPlat Code Coverage"
```

Las pruebas de integración levantan la API en memoria (`WebApplicationFactory`) con SQLite en memoria y un
bróker MQTT simulado, así que no necesitan Docker.

## Medición de rendimiento y recuperación (RNF02 y RNF03)

Con el sistema y el simulador arrancados:

```bash
set -a; . ./.env; set +a
MQTT_HOST=localhost dotnet run --project Domotica.Simulador -c Release -- medir \
  --usuario <usuario> --password <contraseña> \
  --repeticiones 200 --ordenes 50 --recuperacion --caidas 5
```

Mide el tiempo desde que un sensor publica en MQTT hasta que el cambio llega por SignalR, el tiempo de
una orden web hasta que el enchufe confirma su estado y, con `--recuperacion`, reinicia Mosquitto
(`docker compose restart mosquitto`) y mide cuánto tarda el sistema en volver a funcionar. Deja un informe
en Markdown y los datos en CSV en la carpeta `informes/`.

## Seguridad

- Todas las rutas de la API y el hub exigen sesión (JWT). Las contraseñas se guardan con hash PBKDF2.
- Dos roles: **Administrador** (configuración) y **Residente** (consulta y control).
- Máximo de 10 intentos de inicio de sesión por minuto y dirección IP.
- Las contraseñas de las cámaras se cifran con ASP.NET Core Data Protection y la API no las devuelve.
- Mosquitto no acepta conexiones anónimas; el usuario y la contraseña se definen en `.env`, que no se versiona.
- La aplicación está pensada para la red local: no debe publicarse en Internet sin un proxy con HTTPS.
