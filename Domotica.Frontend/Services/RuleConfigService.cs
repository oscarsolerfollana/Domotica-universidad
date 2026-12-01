using Domotica.Shared.Models;
using System.Net.Http.Json;

namespace Domotica.Frontend.Services
{
    /// <summary>
    /// Servicio para obtener la configuración del editor de reglas
    /// </summary>
    public interface IRuleConfigService
    {
        Task<RuleEditorConfig> GetConfigAsync();
    }

    /// <summary>
    /// Implementación que obtiene la configuración desde la API
    /// </summary>
    public class RuleConfigService : IRuleConfigService
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<RuleConfigService> _logger;

        public RuleConfigService(HttpClient httpClient, ILogger<RuleConfigService> logger)
        {
            _httpClient = httpClient;
            _logger = logger;
        }

        public async Task<RuleEditorConfig> GetConfigAsync()
        {
            try
            {
                var config = await _httpClient.GetFromJsonAsync<RuleEditorConfig>("api/rules/config");
                if (config == null)
                    return GetDefaultConfig();

                return config;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error obteniendo configuración de reglas");
                return GetDefaultConfig();
            }
        }

        /// <summary>
        /// Retorna una configuración por defecto simulada
        /// </summary>
        private RuleEditorConfig GetDefaultConfig()
        {
            return new RuleEditorConfig
            {
                AvailableFields = new List<FieldDefinition>
                {
                    new() { Name = "mode", DisplayName = "Modo de la Casa", Type = "select", SelectOptions = new List<string> { "Home", "Away", "Night", "Vacation" } },
                    new() { Name = "zone", DisplayName = "Zona", Type = "select", SelectOptions = new List<string> { "Salon", "Dormitorio", "Cocina", "Pasillo", "Entrada" } },
                    new() { Name = "temperature", DisplayName = "Temperatura", Type = "number" },
                    new() { Name = "humidity", DisplayName = "Humedad", Type = "number" },
                    new() { Name = "motion", DisplayName = "Movimiento Detectado", Type = "select", SelectOptions = new List<string> { "true", "false" } },
                    new() { Name = "time", DisplayName = "Hora", Type = "time" }
                },
                AvailableOperators = new List<OperatorDefinition>
                {
                    new() { Value = "==", DisplayName = "Igual a", CompatibleTypes = new List<string> { "text", "select", "number", "boolean" } },
                    new() { Value = "!=", DisplayName = "No es igual a", CompatibleTypes = new List<string> { "text", "select", "number", "boolean" } },
                    new() { Value = ">", DisplayName = "Mayor que", CompatibleTypes = new List<string> { "number" } },
                    new() { Value = ">=", DisplayName = "Mayor o igual que", CompatibleTypes = new List<string> { "number" } },
                    new() { Value = "<", DisplayName = "Menor que", CompatibleTypes = new List<string> { "number" } },
                    new() { Value = "<=", DisplayName = "Menor o igual que", CompatibleTypes = new List<string> { "number" } },
                    new() { Value = "contains", DisplayName = "Contiene", CompatibleTypes = new List<string> { "text", "select" } }
                },
                AvailableActions = new List<ActionDefinition>
                {
                    new() { Name = "EnviarAlerta", DisplayName = "Enviar Alerta", Parameters = new List<ParameterDefinition> { new() { Name = "title", DisplayName = "Título", Type = "text", Required = true }, new() { Name = "message", DisplayName = "Mensaje", Type = "text", Required = true } } },
                    new() { Name = "TurnOnLight", DisplayName = "Encender Luz", Parameters = new List<ParameterDefinition> { new() { Name = "zone", DisplayName = "Zona", Type = "select", SelectOptions = new List<string> { "Salon", "Dormitorio", "Cocina", "Pasillo", "Entrada" }, Required = true }, new() { Name = "brightness", DisplayName = "Brillo (%)", Type = "number", Required = false } } },
                    new() { Name = "TurnOffLight", DisplayName = "Apagar Luz", Parameters = new List<ParameterDefinition> { new() { Name = "zone", DisplayName = "Zona", Type = "select", SelectOptions = new List<string> { "Salon", "Dormitorio", "Cocina", "Pasillo", "Entrada" }, Required = true } } },
                    new() { Name = "SetTemperature", DisplayName = "Ajustar Temperatura", Parameters = new List<ParameterDefinition> { new() { Name = "zone", DisplayName = "Zona", Type = "select", SelectOptions = new List<string> { "Salon", "Dormitorio", "Cocina", "Pasillo", "Entrada" }, Required = true }, new() { Name = "temperature", DisplayName = "Temperatura (°C)", Type = "number", Required = true } } }
                },
                AvailableTriggers = new List<string> { "MotionDetected", "DoorOpened", "DoorClosed", "WindowOpened", "WindowClosed", "TemperatureChange", "HumidityChange", "TimeTriggered", "ModeChanged" }
            };
        }
    }
}
