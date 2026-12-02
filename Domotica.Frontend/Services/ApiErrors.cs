using System.Text.Json;

namespace Domotica.Frontend.Services;

/// <summary>Extrae un mensaje legible de una respuesta de error de la API (ProblemDetails).</summary>
public static class ApiErrors
{
    public static async Task<string> LeerAsync(HttpResponseMessage r)
    {
        try
        {
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            var raiz = doc.RootElement;
            // ValidationProblem: { "errors": { "": ["mensaje"] } }
            if (raiz.TryGetProperty("errors", out var errores) && errores.ValueKind == JsonValueKind.Object)
                foreach (var campo in errores.EnumerateObject())
                    foreach (var msg in campo.Value.EnumerateArray())
                        return msg.GetString() ?? "";
            if (raiz.TryGetProperty("detail", out var detalle) && detalle.ValueKind == JsonValueKind.String)
                return detalle.GetString()!;
            if (raiz.TryGetProperty("title", out var titulo) && titulo.ValueKind == JsonValueKind.String)
                return titulo.GetString()!;
        }
        catch (JsonException)
        {
        }
        return $"Error {(int)r.StatusCode}.";
    }
}
