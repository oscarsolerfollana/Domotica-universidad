namespace Domotica.Shared.Models
{
    public class SceneDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public class SaveSceneRequest
    {
        public string Name { get; set; } = string.Empty;
    }
}
