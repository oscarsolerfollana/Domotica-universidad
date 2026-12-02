using Microsoft.AspNetCore.DataProtection;

namespace Domotica.API.Services;

/// <summary>
/// Cifra las credenciales que el sistema necesita recuperar en claro (las de las cámaras ONVIF),
/// con la API Data Protection de ASP.NET Core (AES-256-CBC + HMACSHA256). Los valores cifrados
/// llevan el prefijo "enc:"; los que no lo llevan son de versiones anteriores y se cifran al arrancar.
/// </summary>
public interface ICredentialProtector
{
    string Protect(string plain);
    string Unprotect(string stored);
    bool IsProtected(string stored);
}

public class CredentialProtector : ICredentialProtector
{
    private const string Prefijo = "enc:";
    private readonly IDataProtector _protector;

    public CredentialProtector(IDataProtectionProvider provider)
        => _protector = provider.CreateProtector("Domotica.CameraCredentials");

    public bool IsProtected(string stored) => stored.StartsWith(Prefijo, StringComparison.Ordinal);

    public string Protect(string plain)
    {
        if (string.IsNullOrEmpty(plain) || IsProtected(plain)) return plain;
        return Prefijo + _protector.Protect(plain);
    }

    public string Unprotect(string stored)
    {
        if (string.IsNullOrEmpty(stored) || !IsProtected(stored)) return stored;
        return _protector.Unprotect(stored[Prefijo.Length..]);
    }
}
