using System.Text.Json.Serialization;

namespace Domotica.API.Models;

public class ZigbeeDefinition
{
    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("vendor")]
    public string Vendor { get; set; } = string.Empty;

    [JsonPropertyName("model")]
    public string Model { get; set; } = string.Empty;

    // Opcional: exposes (si quieres detectar capacidades)
    [JsonPropertyName("exposes")]
    public List<ZigbeeExpose>? Exposes { get; set; }
}
