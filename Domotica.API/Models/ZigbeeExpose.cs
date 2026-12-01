using Domotica.Shared;
using System.Text.Json.Serialization;

namespace Domotica.API.Models;

public class ZigbeeExpose
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("property")]
    public string? Property { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("access")]
    public int Access { get; set; }

    [JsonPropertyName("unit")]
    public string? Unit { get; set; }

    [JsonPropertyName("value_min")]
    public double? ValueMin { get; set; }

    [JsonPropertyName("value_max")]
    public double? ValueMax { get; set; }

    [JsonPropertyName("values")]
    [JsonConverter(typeof(StringOrNumberListConverter))]
    public List<string>? Values { get; set; }

    [JsonPropertyName("value_on")]
    public string? ValueOn { get; set; }

    [JsonPropertyName("value_off")]
    public string? ValueOff { get; set; }

    [JsonPropertyName("value_toggle")]
    public string? ValueToggle { get; set; }

    [JsonPropertyName("label")]
    public string? Label { get; set; }

    [JsonPropertyName("category")]
    public string? Category { get; set; }

    /// <summary>
    /// Para exposes compuestos (switch, climate, cover, etc.) que contienen sub-propiedades.
    /// </summary>
    [JsonPropertyName("features")]
    public List<ZigbeeExpose>? Features { get; set; }

    // ── Helpers de acceso ───────────────────────────────────────────────────

    /// <summary>(access &amp; 1) != 0 → el dispositivo puede reportar el valor.</summary>
    [JsonIgnore]
    public bool CanRead => (Access & 1) != 0;

    /// <summary>(access &amp; 2) != 0 → se puede escribir el valor.</summary>
    [JsonIgnore]
    public bool CanWrite => (Access & 2) != 0;

    /// <summary>
    /// Aplana recursivamente los exposes incluyendo los features anidados.
    /// Devuelve:
    /// - Todos los exposes hoja (los que tienen Property y no tienen Features, o cuyo Type es composite)
    /// - También devuelve propiedades composite con sus features, para que se puedan seleccionar como un todo
    /// </summary>
    public IEnumerable<ZigbeeExpose> Flatten()
    {
        // Si es un composite, devolvemos primero el composite mismo (si tiene property o name)
        if (Type == "composite" && Features != null && Features.Count > 0)
        {
            // Asegurar que tiene un identificador
            if (!string.IsNullOrEmpty(Property))
            {
                yield return this;
            }
            else if (!string.IsNullOrEmpty(Name))
            {
                // Si no tiene property, usar name como property
                yield return new ZigbeeExpose
                {
                    Type = this.Type,
                    Property = this.Name,
                    Name = this.Name,
                    Access = this.Access,
                    Unit = this.Unit,
                    Label = this.Label ?? this.Name,
                    Category = this.Category,
                    Features = this.Features
                };
            }

            // También devolver las sub-propiedades
            foreach (var f in Features)
                foreach (var leaf in f.Flatten())
                    yield return leaf;
        }
        else if (Features == null || Features.Count == 0)
        {
            // Es una hoja (no tiene sub-propiedades)
            yield return this;
        }
        else
        {
            // Tiene features pero no es composite (p.ej. switch, cover, etc.)
            foreach (var f in Features)
                foreach (var leaf in f.Flatten())
                    yield return leaf;
        }
    }
}
