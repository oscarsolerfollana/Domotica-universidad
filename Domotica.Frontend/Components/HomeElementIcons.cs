using Domotica.Shared.Models;

namespace Domotica.Frontend.Components;

/// <summary>Icono que se muestra para cada tipo de elemento del hogar.</summary>
public static class HomeElementIcons
{
    public static string For(HomeElementType type) => type switch
    {
        HomeElementType.Puerta => "door_1.png",
        HomeElementType.Ventana => "window_1.png",
        HomeElementType.Persiana => "blind_0.png",
        HomeElementType.Cortina => "curtain_0.png",
        HomeElementType.Lampara => "lamp_1.png",
        HomeElementType.Bombilla => "light_1.png",
        HomeElementType.Toldo => "awning_0.png",
        HomeElementType.Radiador => "heater.png",
        HomeElementType.AireAcondicionado => "air_conditioner.png",
        HomeElementType.Temperatura => "temperature.png",
        HomeElementType.CamaraInterior => "inner_camera.png",
        HomeElementType.CamaraExterior => "outter_camera.png",
        HomeElementType.Television => "tv.png",
        HomeElementType.Videoportero => "intercom.png",
        HomeElementType.Garaje => "garage_0.png",
        _ => "door_1.png"
    };
}
