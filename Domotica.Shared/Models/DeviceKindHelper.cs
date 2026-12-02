using System.Text.RegularExpressions;

namespace Domotica.Shared.Models;

public static class DeviceKindHelper
{
    public static DeviceKind FromDescription(string? description)
    {
        if (string.IsNullOrEmpty(description))
            return DeviceKind.SensorPuerta;

        // Los sensores de presencia (mmWave) también son de movimiento: "Human presence sensor"
        if (description.Contains("motion", StringComparison.OrdinalIgnoreCase) ||
            description.Contains("presence", StringComparison.OrdinalIgnoreCase) ||
            description.Contains("occupancy", StringComparison.OrdinalIgnoreCase))
            return DeviceKind.SensorMovimiento;

        if (description.Contains("water", StringComparison.OrdinalIgnoreCase))
            return DeviceKind.SensorInundacion;

        if (description.Contains("door", StringComparison.OrdinalIgnoreCase))
            return DeviceKind.SensorPuerta;

        if (description.Contains("power", StringComparison.OrdinalIgnoreCase))
            return DeviceKind.ActuatorEnchufe;

        if (description.Contains("temperature", StringComparison.OrdinalIgnoreCase) || description.Contains("humidity", StringComparison.OrdinalIgnoreCase))
            return DeviceKind.SensorTemperatura;

        if (description.Contains("thermostat", StringComparison.OrdinalIgnoreCase) || description.Contains("radiator", StringComparison.OrdinalIgnoreCase))
            return DeviceKind.ActuadorTermostato;

        if (Regex.IsMatch(description, @"\bir\b", RegexOptions.IgnoreCase))
            return DeviceKind.Infrarrojo;

        return DeviceKind.SensorPuerta;
    }
}
