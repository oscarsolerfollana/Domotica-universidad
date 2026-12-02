namespace Domotica.API
{
    public class AppConfig
    {
        public string MediaMtxConfigPath { get; set; } = string.Empty;
        public string MediaMtxApiUrl { get; set; } = string.Empty;
        public string MqttBrokerUrl { get; set; } = string.Empty;
        public int MqttBrokerPort { get; set; } = 1883;
        /// <summary>Usuario y contraseña del bróker (variables AppConfig__MqttUsername y AppConfig__MqttPassword).</summary>
        public string MqttUsername { get; set; } = string.Empty;
        public string MqttPassword { get; set; } = string.Empty;
    }
}
