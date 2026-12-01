namespace Domotica.API.Models
{
    public class SecurityState
    {
        public bool ActiveAlert { get; set; }
        public DateTime? LastTriggered { get; set; }
        public string? TriggeredBy { get; set; }
        // Indica si el sistema de seguridad está armado (habilitado)
        public bool Armed { get; set; }
    }
}
