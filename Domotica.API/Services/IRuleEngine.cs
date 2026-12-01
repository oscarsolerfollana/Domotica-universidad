namespace Domotica.API.Services;

/// <summary>
/// Operaciones del motor de reglas que necesitan otros servicios.
/// </summary>
public interface IRuleEngine
{
    /// <summary>Recarga las reglas y los vínculos de elementos que el motor tiene en caché.</summary>
    Task NotifyRulesChangedAsync();
}
