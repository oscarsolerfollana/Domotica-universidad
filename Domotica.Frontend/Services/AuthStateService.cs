using System.Net.Http.Headers;
using System.Text.Json;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Domotica.Frontend.Services;

/// <summary>
/// Sesión del usuario en el navegador (RNF06). El token JWT se guarda en localStorage para
/// no tener que iniciar sesión cada vez que se abre la aplicación.
/// </summary>
public class AuthStateService
{
    private const string Clave = "domotica.session";
    private readonly IJSRuntime _js;
    private readonly NavigationManager _nav;

    public LoginResponse? Session { get; private set; }

    public AuthStateService(IJSRuntime js, NavigationManager nav)
    {
        _js = js;
        _nav = nav;
    }

    public bool IsAuthenticated => Session != null && Session.ExpiresUtc > DateTime.UtcNow;
    public bool IsAdmin => IsAuthenticated && Session!.Role == Roles.Administrador;
    public string? Token => IsAuthenticated ? Session!.Token : null;

    /// <summary>Recupera la sesión guardada (se llama una vez al arrancar).</summary>
    public async Task LoadAsync()
    {
        try
        {
            var json = await _js.InvokeAsync<string?>("localStorage.getItem", Clave);
            Session = string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<LoginResponse>(json);
            if (Session != null && !IsAuthenticated)
                await _js.InvokeVoidAsync("localStorage.removeItem", Clave);
        }
        catch (Exception)
        {
            // localStorage no disponible o contenido no válido: se pide iniciar sesión
            Session = null;
        }
    }

    /// <summary>Guarda la sesión y recarga la aplicación para que todo arranque ya autenticado.</summary>
    public async Task SignInAsync(LoginResponse session)
    {
        Session = session;
        await _js.InvokeVoidAsync("localStorage.setItem", Clave, JsonSerializer.Serialize(session));
        _nav.NavigateTo("/", forceLoad: true);
    }

    public async Task SignOutAsync()
    {
        Session = null;
        try { await _js.InvokeVoidAsync("localStorage.removeItem", Clave); } catch (JSException) { }
        _nav.NavigateTo("/login", forceLoad: true);
    }
}

/// <summary>
/// Añade el token a cada petición a la API. Si la API responde 401 (sesión caducada o
/// revocada), cierra la sesión y vuelve a la pantalla de inicio de sesión.
/// </summary>
public class AuthHeaderHandler : DelegatingHandler
{
    private readonly AuthStateService _auth;

    public AuthHeaderHandler(AuthStateService auth) => _auth = auth;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (_auth.Token is { } token)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await base.SendAsync(request, ct);

        var esLogin = request.RequestUri?.AbsolutePath.StartsWith("/api/auth/", StringComparison.OrdinalIgnoreCase) == true;
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized && !esLogin && _auth.Session != null)
            await _auth.SignOutAsync();

        return response;
    }
}
