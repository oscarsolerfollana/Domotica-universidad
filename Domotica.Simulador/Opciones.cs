namespace Domotica.Simulador;

/// <summary>
/// Opciones de línea de comandos. Cada opción puede darse como argumento (--mqtt-host x) o como
/// variable de entorno (MQTT_HOST=x); el argumento tiene prioridad.
/// </summary>
public class Opciones
{
    private readonly Dictionary<string, string> _args = new(StringComparer.OrdinalIgnoreCase);

    public string Comando { get; }

    public Opciones(string[] args)
    {
        Comando = args.Length > 0 && !args[0].StartsWith("--") ? args[0].ToLowerInvariant() : "ayuda";
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var clave = args[i][2..];
            var valor = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
            _args[clave] = valor;
        }
    }

    public string Texto(string clave, string variable, string porDefecto)
        => _args.TryGetValue(clave, out var v) ? v
         : Environment.GetEnvironmentVariable(variable) is { Length: > 0 } e ? e
         : porDefecto;

    public int Entero(string clave, string variable, int porDefecto)
        => int.TryParse(Texto(clave, variable, ""), out var n) ? n : porDefecto;

    public bool Tiene(string clave) => _args.ContainsKey(clave);

    public string MqttHost => Texto("mqtt-host", "MQTT_HOST", "localhost");
    public int MqttPort => Entero("mqtt-port", "MQTT_PORT", 1883);
    public string MqttUser => Texto("mqtt-user", "MQTT_USER", "");
    public string MqttPassword => Texto("mqtt-password", "MQTT_PASSWORD", "");
}
