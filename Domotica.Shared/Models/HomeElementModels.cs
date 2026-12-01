namespace Domotica.Shared.Models
{
    // Tipo de elemento del hogar
    public enum HomeElementType
    {
        Puerta,
        Ventana,
        Persiana,
        Cortina,
        Lampara,
        Bombilla,
        Toldo,
        Radiador,
        AireAcondicionado,
        Temperatura,
        CamaraInterior,
        CamaraExterior,
        Television,
        Videoportero,
        Garaje
    }

    // DTO para una macro de un elemento: nombre + propiedad + valor concreto
    public class HomeElementMacroDto
    {
        public Guid Id { get; set; }
        public Guid HomeElementId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string DevicePhysicalId { get; set; } = string.Empty;
        public string DeviceFriendlyName { get; set; } = string.Empty;
        public string PropertyName { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }

    // Payload para crear/editar una macro
    public class SaveHomeElementMacroRequest
    {
        public string Name { get; set; } = string.Empty;
        public string DevicePhysicalId { get; set; } = string.Empty;
        public string PropertyName { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }

    // DTO para un elemento del hogar (persiana, bombilla, etc.) — sin posición
    public class HomeElementDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public HomeElementType ElementType { get; set; }
        public Guid? CameraId { get; set; }
        public List<HomeElementBindingDto> Bindings { get; set; } = new();
        public List<HomeElementMacroDto> Macros { get; set; } = new();
    }

    // DTO para una propiedad vinculada a un dispositivo
    public class HomeElementBindingDto
    {
        public Guid Id { get; set; }
        public Guid HomeElementId { get; set; }
        public string DevicePhysicalId { get; set; } = string.Empty;
        public string DeviceFriendlyName { get; set; } = string.Empty;
        public string PropertyName { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        // Valor actual (rellenado en runtime, no persistido)
        public string? CurrentValue { get; set; }
        // Indica si la propiedad admite escritura (Access bit 2)
        public bool IsWritable { get; set; }

        // Metadatos de tipo procedentes de DeviceProperty (Zigbee2MQTT exposes)
        public string Type { get; set; } = string.Empty;
        public string? ValuesJson { get; set; }
        public double? MinValue { get; set; }
        public double? MaxValue { get; set; }
        public string? Unit { get; set; }

        // Propiedad de cambio de estado
        public bool IsStateChangeProperty { get; set; }
        public string? StateValueOn { get; set; }
        public string StateOperatorOn { get; set; } = "=";
        public string? StateValueOff { get; set; }
        public string StateOperatorOff { get; set; } = "=";
    }

    // Payload para crear/editar un elemento (sin posición)
    public class SaveHomeElementRequest
    {
        public string Name { get; set; } = string.Empty;
        public HomeElementType ElementType { get; set; }
        public Guid? CameraId { get; set; }
        public List<SaveHomeElementBindingRequest> Bindings { get; set; } = new();
        public List<SaveHomeElementMacroRequest> Macros { get; set; } = new();
    }

    public class SaveHomeElementBindingRequest
    {
        public string DevicePhysicalId { get; set; } = string.Empty;
        public string PropertyName { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;

        public bool IsStateChangeProperty { get; set; }
        public string? StateValueOn { get; set; }
        public string StateOperatorOn { get; set; } = "=";
        public string? StateValueOff { get; set; }
        public string StateOperatorOff { get; set; } = "=";
    }
}
