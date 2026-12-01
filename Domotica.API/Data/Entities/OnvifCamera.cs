using System.ComponentModel.DataAnnotations;

namespace Domotica.API.Data.Entities;

public class Camera
{
    [Key]
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public string Host { get; set; } = "";

    public int Port { get; set; } = 2020;

    public string Username { get; set; } = "";

    public string Password { get; set; } = "";
}
