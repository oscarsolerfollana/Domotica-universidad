namespace Domotica.API
{
    public class AppConfig
    {
        public string MediaMtxConfigPath { get; set; } = string.Empty;
        public string MediaMtxApiUrl { get; set; } = string.Empty;
        public string MqttBrokerUrl { get; set; } = string.Empty;
        public int MqttBrokerPort { get; set; } = 1883;
    }
}
