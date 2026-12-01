using System.Text.Json;
using System.Text.Json.Serialization;

namespace Domotica.Shared
{
    /// <summary>
    /// Convierte arrays JSON que pueden mezclar strings y números en List&lt;string&gt;.
    /// </summary>
    public class StringOrNumberListConverter : JsonConverter<List<string>?>
    {
        public override List<string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
                return null;

            var list = new List<string>();
            if (reader.TokenType != JsonTokenType.StartArray)
                throw new JsonException("Expected start of array.");

            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                list.Add(reader.TokenType switch
                {
                    JsonTokenType.String => reader.GetString() ?? string.Empty,
                    JsonTokenType.Number => reader.TryGetInt64(out var l) ? l.ToString() : reader.GetDouble().ToString(),
                    JsonTokenType.True => "true",
                    JsonTokenType.False => "false",
                    _ => reader.GetString() ?? string.Empty
                });
            }
            return list;
        }

        public override void Write(Utf8JsonWriter writer, List<string>? value, JsonSerializerOptions options)
        {
            if (value is null) { writer.WriteNullValue(); return; }
            writer.WriteStartArray();
            foreach (var item in value) writer.WriteStringValue(item);
            writer.WriteEndArray();
        }
    }


    public class ZigbeeDevice
    {
        public string? ieee_address { get; set; }
        public string? friendly_name { get; set; }
        public string? type { get; set; }
        public Definition? definition { get; set; }

        public class Definition
        {
            public string? model { get; set; }
            public string? vendor { get; set; }
            public string? description { get; set; }

            /// <summary>
            /// Capacidades expuestas por el dispositivo según Zigbee2MQTT.
            /// Se deserializa desde zigbee2mqtt/bridge/devices.
            /// </summary>
            [JsonPropertyName("exposes")]
            public List<ExposeDto>? exposes { get; set; }
        }

        /// <summary>
        /// DTO plano de un expose de Zigbee2MQTT, compatible con Blazor WASM.
        /// </summary>
        public class ExposeDto
        {
            [JsonPropertyName("type")]
            public string? type { get; set; }

            [JsonPropertyName("property")]
            public string? property { get; set; }

            [JsonPropertyName("name")]
            public string? name { get; set; }

            [JsonPropertyName("access")]
            public int access { get; set; }

            [JsonPropertyName("unit")]
            public string? unit { get; set; }

            [JsonPropertyName("value_min")]
            public double? value_min { get; set; }

            [JsonPropertyName("value_max")]
            public double? value_max { get; set; }

            [JsonPropertyName("values")]
            [JsonConverter(typeof(StringOrNumberListConverter))]
            public List<string>? values { get; set; }

            [JsonPropertyName("label")]
            public string? label { get; set; }

            [JsonPropertyName("features")]
            public List<ExposeDto>? features { get; set; }

            [JsonIgnore]
            public bool CanRead => (access & 1) != 0;

            [JsonIgnore]
            public bool CanWrite => (access & 2) != 0;

            /// <summary>Aplana recursivamente devolviendo los exposes hoja.</summary>
            public IEnumerable<ExposeDto> Flatten()
            {
                if (features == null || features.Count == 0)
                {
                    yield return this;
                }
                else
                {
                    foreach (var f in features)
                        foreach (var leaf in f.Flatten())
                            yield return leaf;
                }
            }
        }
    }
}
