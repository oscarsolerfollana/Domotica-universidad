namespace Domotica.Shared.Models
{
    /// <summary>Una serie del histórico: una propiedad de un dispositivo con lecturas guardadas.</summary>
    public class HistorySeriesDto
    {
        public string DeviceId { get; set; } = string.Empty;
        public string DeviceName { get; set; } = string.Empty;
        public string PropertyName { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string? Unit { get; set; }
        public int Count { get; set; }
        public DateTime LastUtc { get; set; }
    }

    public class HistoryPointDto
    {
        public DateTime TimestampUtc { get; set; }
        public string Value { get; set; } = string.Empty;
        public double? NumericValue { get; set; }
    }

    /// <summary>Lecturas de una propiedad en un intervalo, con un resumen de los valores numéricos.</summary>
    public class HistoryResultDto
    {
        public string DeviceId { get; set; } = string.Empty;
        public string PropertyName { get; set; } = string.Empty;
        public DateTime FromUtc { get; set; }
        public DateTime ToUtc { get; set; }
        public double? Min { get; set; }
        public double? Max { get; set; }
        public double? Average { get; set; }
        public List<HistoryPointDto> Points { get; set; } = new();
    }
}
