using Domotica.Simulador;

var o = new Opciones(args);
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

try
{
    switch (o.Comando)
    {
        case "simular":
            await new Simulador(o).EjecutarAsync(cts.Token);
            return 0;
        case "medir":
            return await new Medidor(o).EjecutarAsync(cts.Token);
        default:
            Console.WriteLine("""
                Domotica.Simulador: prueba el sistema sin hardware Zigbee.

                  simular   Simula Zigbee2MQTT: puerta, temperatura, movimiento, enchufe y una sonda.
                            --rapido N      acelera los cambios N veces (por defecto 1)
                  medir     Mide la latencia de extremo a extremo y genera un informe (Markdown y CSV).
                            --api URL       (por defecto http://localhost:8080)
                            --usuario U --password P    usuario de la aplicación
                            --repeticiones N            cambios de sensor a medir (100)
                            --ordenes N                 órdenes al enchufe a medir (30)
                            --recuperacion ["comando"]  reinicia el bróker y mide la recuperación
                                                        (por defecto: docker compose restart mosquitto)
                            --caidas N                  número de reinicios (3)
                            --salida CARPETA            dónde guardar el informe (informes)

                Conexión MQTT (argumento o variable de entorno):
                  --mqtt-host (MQTT_HOST)  --mqtt-port (MQTT_PORT)  --mqtt-user (MQTT_USER)  --mqtt-password (MQTT_PASSWORD)
                """);
            return o.Comando == "ayuda" ? 0 : 2;
    }
}
catch (OperationCanceledException)
{
    return 0;
}
catch (InvalidOperationException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}
