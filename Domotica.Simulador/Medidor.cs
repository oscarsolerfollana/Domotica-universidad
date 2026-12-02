using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;

namespace Domotica.Simulador;

/// <summary>
/// Mide el sistema de extremo a extremo, igual que lo vería un navegador:
///  - RNF02: tiempo desde que un sensor publica en MQTT hasta que el cambio llega por SignalR.
///  - Órdenes: tiempo desde la petición a la API hasta que el actuador confirma su nuevo estado.
///  - RNF03 (opcional): tiempo de recuperación tras reiniciar el bróker.
/// Todas las marcas de tiempo salen del mismo reloj (Stopwatch), así que no hace falta sincronizar relojes.
/// </summary>
public class Medidor
{
    private const double UmbralRnf02Ms = 1000;
    private readonly Opciones _o;
    private readonly string _api;
    private readonly ConcurrentDictionary<string, Esperando> _esperas = new();
    private readonly StringBuilder _csv = new("prueba;n;latencia_ms\n");

    private sealed record Esperando(string Propiedad, string Valor, TaskCompletionSource<long> Tcs);

    public Medidor(Opciones o)
    {
        _o = o;
        _api = o.Texto("api", "API_URL", "http://localhost:8080").TrimEnd('/');
    }

    public async Task<int> EjecutarAsync(CancellationToken ct)
    {
        var n = _o.Entero("repeticiones", "MEDIR_REPETICIONES", 100);
        var usuario = _o.Texto("usuario", "MEDIR_USUARIO", "");
        var clave = _o.Texto("password", "MEDIR_PASSWORD", "");
        if (usuario == "" || clave == "")
        {
            Console.Error.WriteLine("Faltan --usuario y --password (o MEDIR_USUARIO y MEDIR_PASSWORD): un usuario de la aplicación.");
            return 2;
        }

        // 1. Iniciar sesión en la API
        using var http = new HttpClient { BaseAddress = new Uri(_api + "/"), Timeout = TimeSpan.FromSeconds(10) };
        var login = await http.PostAsJsonAsync("api/auth/login", new { username = usuario, password = clave }, ct);
        if (!login.IsSuccessStatusCode)
        {
            Console.Error.WriteLine($"No se pudo iniciar sesión en {_api}: {(int)login.StatusCode}.");
            return 2;
        }
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
        http.DefaultRequestHeaders.Authorization = new("Bearer", token);

        // 2. Conexión en tiempo real, como el navegador
        var reloj = Stopwatch.StartNew();
        await using var hub = new HubConnectionBuilder()
            .WithUrl(_api + "/sensorhub", o => o.AccessTokenProvider = () => Task.FromResult<string?>(token))
            .WithAutomaticReconnect()
            .Build();
        hub.On<JsonElement>("SensorStateUpdated", e => AlRecibir(e, reloj.ElapsedTicks));
        await hub.StartAsync(ct);

        // 3. Cliente MQTT que hace de sensor
        await using var mqtt = new Mqtt(_o, "Domotica.Medidor-" + Guid.NewGuid().ToString("N")[..6]);
        await mqtt.ConectarAsync(ct, 1000);

        Console.WriteLine($"Midiendo contra {_api} y {_o.MqttHost}:{_o.MqttPort} ({n} repeticiones)…");

        // Calentamiento: la primera vez se cargan cachés y conexiones; no cuenta
        for (int i = 0; i < 5; i++) await SensorAsync(mqtt, reloj, i % 2 == 0, ct);

        var sensor = new List<double>();
        int perdidosSensor = 0;
        for (int i = 0; i < n && !ct.IsCancellationRequested; i++)
        {
            var ms = await SensorAsync(mqtt, reloj, i % 2 == 0, ct);
            if (ms is { } v) { sensor.Add(v); _csv.AppendLine($"sensor;{i + 1};{v.ToString("F2", CultureInfo.InvariantCulture)}"); }
            else perdidosSensor++;
            await Task.Delay(200, ct);
        }
        Console.WriteLine($"  Sensor → navegador: {Resumen(sensor)}");

        var ordenes = new List<double>();
        int perdidasOrden = 0;
        var nOrdenes = Math.Min(n, _o.Entero("ordenes", "MEDIR_ORDENES", 30));
        for (int i = 0; i < nOrdenes && !ct.IsCancellationRequested; i++)
        {
            var ms = await OrdenAsync(http, reloj, i % 2 == 0 ? "ON" : "OFF", ct);
            if (ms is { } v) { ordenes.Add(v); _csv.AppendLine($"orden;{i + 1};{v.ToString("F2", CultureInfo.InvariantCulture)}"); }
            else perdidasOrden++;
            await Task.Delay(300, ct);
        }
        Console.WriteLine(ordenes.Count > 0
            ? $"  Orden web → enchufe → navegador: {Resumen(ordenes)}"
            : "  Orden web → enchufe: sin respuesta (¿está arrancado el simulador?)");

        // 4. Recuperación tras caída del bróker (solo si se pide)
        var recuperaciones = new List<(double Total, double DesdeBroker)>();
        string? comando = _o.Tiene("recuperacion") ? _o.Texto("recuperacion", "", "") : null;
        if (comando == "true") comando = "docker compose restart mosquitto";
        if (comando != null)
        {
            var veces = _o.Entero("caidas", "MEDIR_CAIDAS", 3);
            for (int i = 0; i < veces && !ct.IsCancellationRequested; i++)
            {
                var r = await RecuperacionAsync(mqtt, reloj, comando, ct);
                if (r is { } x)
                {
                    recuperaciones.Add(x);
                    _csv.AppendLine($"recuperacion;{i + 1};{x.DesdeBroker.ToString("F0", CultureInfo.InvariantCulture)}");
                    Console.WriteLine($"  Caída {i + 1}: el dato vuelve a llegar {x.DesdeBroker / 1000:F1} s después de que el bróker esté disponible");
                }
                else Console.WriteLine($"  Caída {i + 1}: el sistema NO se ha recuperado en 120 s");
                await Task.Delay(3000, ct);
            }
        }

        var informe = Informe(n, sensor, perdidosSensor, ordenes, perdidasOrden, nOrdenes, comando, recuperaciones);
        var carpeta = _o.Texto("salida", "MEDIR_SALIDA", "informes");
        Directory.CreateDirectory(carpeta);
        var nombre = $"medicion-{DateTime.Now:yyyyMMdd-HHmmss}";
        await File.WriteAllTextAsync(Path.Combine(carpeta, nombre + ".md"), informe, ct);
        await File.WriteAllTextAsync(Path.Combine(carpeta, nombre + ".csv"), _csv.ToString(), ct);
        Console.WriteLine($"Informe: {Path.GetFullPath(Path.Combine(carpeta, nombre + ".md"))}");

        return sensor.Count > 0 && Percentil(sensor, 95) < UmbralRnf02Ms ? 0 : 1;
    }

    // ─── Pruebas ──────────────────────────────────────────────────────────

    private async Task<double?> SensorAsync(Mqtt mqtt, Stopwatch reloj, bool valor, CancellationToken ct)
    {
        var espera = Esperar(Simulador.Sonda, "contact", valor ? "true" : "false");
        var t0 = reloj.ElapsedTicks;
        await mqtt.PublicarAsync($"zigbee2mqtt/{Simulador.Sonda}", $$"""{"contact":{{(valor ? "true" : "false")}},"linkquality":150}""");
        return await Resultado(espera, t0, TimeSpan.FromSeconds(5), ct);
    }

    private async Task<double?> OrdenAsync(HttpClient http, Stopwatch reloj, string estado, CancellationToken ct)
    {
        var espera = Esperar("Enchufe salón", "state", estado);
        var t0 = reloj.ElapsedTicks;
        var r = await http.PostAsJsonAsync("api/zigbee/set", new { friendlyName = "Enchufe salón", property = "state", value = estado }, ct);
        if (!r.IsSuccessStatusCode) { _esperas.TryRemove("Enchufe salón", out _); return null; }
        return await Resultado(espera, t0, TimeSpan.FromSeconds(5), ct);
    }

    /// <summary>
    /// Reinicia el bróker con el comando indicado y publica la sonda cada 250 ms hasta que el cambio
    /// vuelve a llegar al navegador. Devuelve el tiempo total y el tiempo desde que el bróker vuelve.
    /// </summary>
    private async Task<(double Total, double DesdeBroker)?> RecuperacionAsync(Mqtt mqtt, Stopwatch reloj, string comando, CancellationToken ct)
    {
        Console.WriteLine($"  Reiniciando el bróker: {comando}");
        var inicio = reloj.ElapsedTicks;
        var psi = new ProcessStartInfo(OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh")
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
        };
        psi.ArgumentList.Add(OperatingSystem.IsWindows() ? "/c" : "-c");
        psi.ArgumentList.Add(comando);
        using (var p = Process.Start(psi)!)
        {
            await p.WaitForExitAsync(ct);
            if (p.ExitCode != 0)
            {
                Console.WriteLine("  El comando de reinicio ha fallado: " + (await p.StandardError.ReadToEndAsync(ct)).Trim());
                return null;
            }
        }
        var brokerListo = reloj.ElapsedTicks;

        var limite = TimeSpan.FromSeconds(120);
        var valor = false;
        while (Ms(brokerListo, reloj.ElapsedTicks) < limite.TotalMilliseconds && !ct.IsCancellationRequested)
        {
            if (!mqtt.Conectado) { await Task.Delay(250, ct); continue; }
            valor = !valor;
            var espera = Esperar(Simulador.Sonda, "contact", valor ? "true" : "false");
            var t0 = reloj.ElapsedTicks;
            await mqtt.PublicarAsync($"zigbee2mqtt/{Simulador.Sonda}", $$"""{"contact":{{(valor ? "true" : "false")}}}""");
            if (await Resultado(espera, t0, TimeSpan.FromMilliseconds(250), ct) != null)
            {
                var fin = reloj.ElapsedTicks;
                return (Ms(inicio, fin), Ms(brokerListo, fin));
            }
        }
        return null;
    }

    // ─── Recepción de SignalR ─────────────────────────────────────────────

    private Esperando Esperar(string dispositivo, string propiedad, string valor)
    {
        var e = new Esperando(propiedad, valor, new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously));
        _esperas[dispositivo] = e;
        return e;
    }

    private void AlRecibir(JsonElement e, long ticks)
    {
        if (!e.TryGetProperty("name", out var nombre) || !_esperas.TryGetValue(nombre.GetString() ?? "", out var espera)) return;
        if (!e.TryGetProperty("data", out var datos) || !datos.TryGetProperty(espera.Propiedad, out var v)) return;
        var texto = v.ValueKind switch
        {
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.String => v.GetString(),
            _ => v.ToString()
        };
        // La API convierte ON/OFF en true/false según value_on/value_off de Zigbee2MQTT
        if (string.Equals(Normalizar(texto), Normalizar(espera.Valor), StringComparison.OrdinalIgnoreCase))
            espera.Tcs.TrySetResult(ticks);
    }

    private static string? Normalizar(string? v) => v?.ToUpperInvariant() switch
    {
        "ON" => "true",
        "OFF" => "false",
        _ => v
    };

    private static async Task<double?> Resultado(Esperando e, long t0, TimeSpan limite, CancellationToken ct)
    {
        var fin = await Task.WhenAny(e.Tcs.Task, Task.Delay(limite, ct));
        return fin == e.Tcs.Task ? Ms(t0, e.Tcs.Task.Result) : null;
    }

    // ─── Estadística e informe ────────────────────────────────────────────

    // Decimales con coma, como en el documento (el programa se compila sin datos de culturas)
    private static readonly NumberFormatInfo Coma = new() { NumberDecimalSeparator = "," };

    private static double Ms(long desde, long hasta) => (hasta - desde) * 1000.0 / Stopwatch.Frequency;

    private static double Percentil(List<double> datos, double p)
    {
        var o = datos.OrderBy(x => x).ToList();
        var pos = (p / 100) * (o.Count - 1);
        var i = (int)Math.Floor(pos);
        return i + 1 < o.Count ? o[i] + (pos - i) * (o[i + 1] - o[i]) : o[i];
    }

    private static string F(double ms) => ms.ToString("F1", Coma);

    private static string Resumen(List<double> d) => d.Count == 0 ? "sin datos"
        : $"media {F(d.Average())} ms · mediana {F(Percentil(d, 50))} ms · p95 {F(Percentil(d, 95))} ms · máx. {F(d.Max())} ms";

    private static string Fila(string nombre, List<double> d, int perdidos) => d.Count == 0
        ? $"| {nombre} | 0 | {perdidos} | – | – | – | – | – | – |"
        : $"| {nombre} | {d.Count} | {perdidos} | {F(d.Min())} | {F(d.Average())} | {F(Percentil(d, 50))} | {F(Percentil(d, 95))} | {F(Percentil(d, 99))} | {F(d.Max())} |";

    private string Informe(int n, List<double> sensor, int perdidosSensor, List<double> ordenes, int perdidasOrden,
                           int nOrdenes, string? comando, List<(double Total, double DesdeBroker)> recs)
    {
        var p95 = sensor.Count > 0 ? Percentil(sensor, 95) : double.NaN;
        var cumple = sensor.Count > 0 && p95 < UmbralRnf02Ms;
        var sb = new StringBuilder();
        sb.AppendLine("# Informe de medición del sistema domótico");
        sb.AppendLine();
        sb.AppendLine($"- Fecha: {DateTime.Now:dd/MM/yyyy HH:mm:ss}");
        sb.AppendLine($"- Equipo: {Environment.MachineName} · {System.Runtime.InteropServices.RuntimeInformation.OSDescription} · .NET {Environment.Version}");
        sb.AppendLine($"- API: {_api} · Bróker MQTT: {_o.MqttHost}:{_o.MqttPort}");
        sb.AppendLine("- Origen de los datos: mensajes con el formato de Zigbee2MQTT publicados en el bróker real " +
                      "(sensor «Sonda medición» y enchufe del simulador). No incluye el tramo de radio Zigbee.");
        sb.AppendLine("- Método: el mismo proceso publica en MQTT y recibe el cambio por SignalR, como un navegador; " +
                      "las dos marcas de tiempo salen del mismo reloj (Stopwatch).");
        sb.AppendLine();
        sb.AppendLine("## Latencias (ms)");
        sb.AppendLine();
        sb.AppendLine("| Prueba | Muestras | Perdidas | Mín. | Media | Mediana | p95 | p99 | Máx. |");
        sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|");
        sb.AppendLine(Fila("Sensor → navegador (RNF02)", sensor, perdidosSensor));
        sb.AppendLine(Fila("Orden web → enchufe → navegador", ordenes, perdidasOrden));
        sb.AppendLine();
        sb.AppendLine("La orden al enchufe incluye un retardo de 30 a 80 ms que el simulador añade a propósito para imitar a un actuador real.");
        sb.AppendLine();
        sb.AppendLine($"**RNF02** (cambio visible en menos de 1 s en el 95 % de los casos): p95 = {(sensor.Count > 0 ? F(p95) + " ms" : "sin datos")} → **{(cumple ? "CUMPLE" : "NO CUMPLE")}**.");
        if (perdidosSensor > 0)
            sb.AppendLine($"Se perdieron {perdidosSensor} de {n} cambios (sin llegar en 5 s).");
        sb.AppendLine();
        sb.AppendLine("## Recuperación tras caída del bróker (RNF03)");
        sb.AppendLine();
        if (comando == null)
        {
            sb.AppendLine("No se ejecutó (usar --recuperacion).");
        }
        else
        {
            sb.AppendLine($"Comando de caída: `{comando}`. Tras cada reinicio se publica la sonda cada 250 ms hasta que el cambio vuelve a verse.");
            sb.AppendLine();
            sb.AppendLine("| Caída | Tiempo total (s) | Desde que el bróker está disponible (s) |");
            sb.AppendLine("|---:|---:|---:|");
            for (int i = 0; i < recs.Count; i++)
                sb.AppendLine($"| {i + 1} | {(recs[i].Total / 1000).ToString("F1", Coma)} | {(recs[i].DesdeBroker / 1000).ToString("F1", Coma)} |");
            sb.AppendLine();
            sb.AppendLine("La API espera 5 s tras perder la conexión antes de reconectar (MqttService.OnDisconnected), " +
                          "así que la mayor parte del tiempo de recuperación es esa espera fija.");
            sb.AppendLine();
            sb.AppendLine(recs.Count > 0
                ? "**RNF03**: el sistema se recupera solo, sin reiniciar la API → **CUMPLE**."
                : "**RNF03**: el sistema no se recuperó → **NO CUMPLE**.");
        }
        return sb.ToString();
    }
}
