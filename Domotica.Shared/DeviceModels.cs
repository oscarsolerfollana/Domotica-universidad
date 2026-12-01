using System.Text.Json.Serialization;

namespace Domotica.Shared.Models;

// ===============================
// ENUMS
// ===============================

public enum HouseMode
{
    Normal,
    Fuera,
    Noche,
    Vacaciones
}

public enum DeviceCategory
{
    Sensor,
    Actuator,
    Camera
}

public enum SensorType
{
    Puerta,
    Ventana,
    Temperatura,
    Inundacion,
    Gas
}

public enum ActuatorType
{
    Enchufe,
    Luz,
    Persiana,
    Garaje
}

public enum DeviceKind
{
    SensorPuerta,
    SensorVentana,
    SensorTemperatura,
    SensorGas,
    SensorInundacion,
    SensorMovimiento,
    ActuatorLuz,
    ActuatorEnchufe,
    ActuatorPersiana,
    ActuatorGaraje,
    ActuadorTermostato,
    Camera,
    Infrarrojo
}

// ===============================
// BASE DEVICE (Polimórfico)
// ===============================

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(SensorDevice), "sensor")]
[JsonDerivedType(typeof(ActuatorDevice), "actuator")]
[JsonDerivedType(typeof(CameraDevice), "camera")]
public abstract record DeviceBase(
    string Id,
    string Name,
    DeviceCategory Category,
    bool Online,
    DateTimeOffset LastSeenUtc
);

// ===============================
// SENSOR
// ===============================

public record SensorDevice(
    string Id,
    string Name,
    SensorType SensorType,
    bool Online,
    DateTimeOffset LastSeenUtc,
    double? NumericValue,
    string Unit,
    bool? BinaryState,      // abierto/cerrado, detectado/no detectado
    int BatteryPercent
) : DeviceBase(
    Id,
    Name,
    DeviceCategory.Sensor,
    Online,
    LastSeenUtc
);

// ===============================
// ACTUATOR
// ===============================

public record ActuatorDevice(
    string Id,
    string Name,
    ActuatorType ActuatorType,
    bool Online,
    DateTimeOffset LastSeenUtc,
    bool PowerState,       // on/off
    int? LevelPercent      // persiana: 0..100
) : DeviceBase(
    Id,
    Name,
    DeviceCategory.Actuator,
    Online,
    LastSeenUtc
);

// ===============================
// CAMERA
// ===============================

public record CameraDevice(
    string Id,
    string Name,
    bool Online,
    DateTimeOffset LastSeenUtc,
    string SnapshotUrl,
    bool Recording
) : DeviceBase(
    Id,
    Name,
    DeviceCategory.Camera,
    Online,
    LastSeenUtc
);

// ===============================
// ALERTA STATE
// ===============================

public record AlertState(
    bool Armed,
    bool Triggered,
    string? TriggerReason,
    DateTimeOffset? TriggeredAtUtc
);





