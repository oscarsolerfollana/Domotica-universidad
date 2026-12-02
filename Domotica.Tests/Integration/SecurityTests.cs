using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Domotica.API.Data;
using Domotica.API.Data.Entities;
using Domotica.API.Services;
using Domotica.Shared.Models;
using Domotica.Tests.Infra;
using Microsoft.Extensions.DependencyInjection;

namespace Domotica.Tests.Integration;

/// <summary>
/// Pruebas de seguridad (RNF06): alta del primer administrador, inicio de sesión, roles
/// y cifrado de las credenciales de las cámaras.
/// </summary>
public class SecurityTests : IClassFixture<DomoticaApiFactory>
{
    private readonly DomoticaApiFactory _factory;

    public SecurityTests(DomoticaApiFactory factory) => _factory = factory;

    private static HttpClient ConToken(HttpClient c, string token)
    {
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    [Theory]
    [InlineData("api/home-elements")]
    [InlineData("api/rules")]
    [InlineData("api/history/series")]
    [InlineData("api/sensors/states")]
    public async Task Sin_sesion_la_API_responde_401(string ruta)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync(ruta)).StatusCode);

    [Fact]
    public async Task Sin_sesion_no_se_puede_abrir_la_conexion_de_tiempo_real()
    {
        var r = await _factory.CreateClient().PostAsync("sensorhub/negotiate?negotiateVersion=1", null);
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Un_token_manipulado_no_sirve()
    {
        var valido = _factory.CreateAdminClient().DefaultRequestHeaders.Authorization!.Parameter!;
        var manipulado = valido[..^4] + (valido[^4..] == "AAAA" ? "BBBB" : "AAAA");

        var r = await ConToken(_factory.CreateClient(), manipulado).GetAsync("api/home-elements");
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task El_residente_puede_ver_y_controlar_pero_no_administrar()
    {
        var residente = _factory.CreateClientAs(Roles.Residente);

        Assert.Equal(HttpStatusCode.OK, (await residente.GetAsync("api/home-elements")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await residente.PostAsJsonAsync("api/zigbee/set",
            new { friendlyName = "Enchufe", property = "state", value = "ON" })).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await residente.PostAsJsonAsync("api/home-elements",
            new SaveHomeElementRequest { Name = "x", ElementType = HomeElementType.Puerta })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await residente.GetAsync("api/rules")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await residente.PostAsync("api/zigbee/start-pairing", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await residente.GetAsync("api/users")).StatusCode);
    }

    [Fact]
    public async Task El_administrador_gestiona_usuarios_pero_no_puede_quedarse_sin_administradores()
    {
        var admin = _factory.CreateAdminClient();

        var crear = await admin.PostAsJsonAsync("api/users", new CreateUserRequest { Username = "maria", Password = "contraseña-de-maria", Role = Roles.Residente });
        Assert.Equal(HttpStatusCode.Created, crear.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("api/users",
            new CreateUserRequest { Username = "maria", Password = "otra-contraseña", Role = Roles.Residente })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("api/users",
            new CreateUserRequest { Username = "pepe", Password = "otra-contraseña", Role = "Root" })).StatusCode);

        var usuarios = await admin.GetFromJsonAsync<List<UserDto>>("api/users");
        var maria = usuarios!.Single(u => u.Username == "maria");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"api/users/{maria.Id}")).StatusCode);

        // Borrar a todos los administradores menos uno; el último no se puede borrar
        var admins = (await admin.GetFromJsonAsync<List<UserDto>>("api/users"))!.Where(u => u.Role == Roles.Administrador).ToList();
        foreach (var a in admins.Skip(1))
            await admin.DeleteAsync($"api/users/{a.Id}");
        var ultimo = await admin.DeleteAsync($"api/users/{admins[0].Id}");
        Assert.Equal(HttpStatusCode.BadRequest, ultimo.StatusCode);
    }

    [Fact]
    public async Task Las_contrasenas_de_las_camaras_se_guardan_cifradas_y_no_se_devuelven()
    {
        var admin = _factory.CreateAdminClient();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<ICredentialProtector>();
            db.Cameras.Add(new Camera { Id = Guid.NewGuid(), Name = "Entrada", Host = "192.168.1.50", Port = 2020, Username = "admin", Password = protector.Protect("secreto-camara") });
            await db.SaveChangesAsync();

            var guardada = db.Cameras.Single(c => c.Name == "Entrada").Password;
            Assert.StartsWith("enc:", guardada);
            Assert.DoesNotContain("secreto-camara", guardada);

            // Los servicios internos sí pueden recuperarla
            var internas = await scope.ServiceProvider.GetRequiredService<ICameraService>().GetCamerasWithCredentialsAsync();
            Assert.Equal("secreto-camara", internas.Single(c => c.Name == "Entrada").Password);
        }

        var camaras = await admin.GetFromJsonAsync<List<OnvifCameraDto>>("api/cameras");
        Assert.All(camaras!, c => Assert.Equal(string.Empty, c.Password));
    }

    [Fact]
    public void El_cifrado_es_reversible_y_no_cifra_dos_veces()
    {
        using var scope = _factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<ICredentialProtector>();

        var cifrada = protector.Protect("clave");
        Assert.Equal(cifrada, protector.Protect(cifrada));
        Assert.Equal("clave", protector.Unprotect(cifrada));
        Assert.Equal("antigua-en-claro", protector.Unprotect("antigua-en-claro"));
        Assert.Equal(string.Empty, protector.Protect(string.Empty));
    }
}

/// <summary>Primer arranque con la base de datos vacía (en su propia API: necesita que no haya usuarios).</summary>
public class FirstRunTests : IClassFixture<DomoticaApiFactory>
{
    private readonly DomoticaApiFactory _factory;

    public FirstRunTests(DomoticaApiFactory factory) => _factory = factory;

    private static HttpClient ConToken(HttpClient c, string token)
    {
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    [Fact]
    public async Task Primer_arranque_alta_del_administrador_e_inicio_de_sesion()
    {
        var anonimo = _factory.CreateClient();

        // Al principio no hay usuarios: hay que crear el administrador
        Assert.True((await anonimo.GetFromJsonAsync<AuthStatusDto>("api/auth/status"))!.SetupRequired);

        // Contraseña demasiado corta
        var corta = await anonimo.PostAsJsonAsync("api/auth/setup", new LoginRequest { Username = "admin", Password = "123" });
        Assert.Equal(HttpStatusCode.BadRequest, corta.StatusCode);

        var setup = await anonimo.PostAsJsonAsync("api/auth/setup", new LoginRequest { Username = "admin", Password = "una-contraseña-larga" });
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        Assert.Equal(Roles.Administrador, (await setup.Content.ReadFromJsonAsync<LoginResponse>())!.Role);

        // Ya no se puede repetir
        var otra = await anonimo.PostAsJsonAsync("api/auth/setup", new LoginRequest { Username = "intruso", Password = "otra-contraseña-larga" });
        Assert.Equal(HttpStatusCode.Conflict, otra.StatusCode);
        Assert.False((await anonimo.GetFromJsonAsync<AuthStatusDto>("api/auth/status"))!.SetupRequired);

        // Contraseña incorrecta y usuario inexistente: 401 con el mismo mensaje
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonimo.PostAsJsonAsync("api/auth/login", new LoginRequest { Username = "admin", Password = "no-es-esta" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonimo.PostAsJsonAsync("api/auth/login", new LoginRequest { Username = "nadie", Password = "una-contraseña-larga" })).StatusCode);

        // Inicio de sesión correcto: el token da acceso a la API
        var login = await anonimo.PostAsJsonAsync("api/auth/login", new LoginRequest { Username = "admin", Password = "una-contraseña-larga" });
        var token = (await login.Content.ReadFromJsonAsync<LoginResponse>())!.Token;
        var cliente = ConToken(_factory.CreateClient(), token);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("api/home-elements")).StatusCode);

        // La contraseña se guarda como hash, no en claro
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var admin = db.Users.Single(u => u.Username == "admin");
        Assert.DoesNotContain("una-contraseña-larga", admin.PasswordHash);
    }
}

/// <summary>Límite de intentos de inicio de sesión (en su propia API para no afectar a otras pruebas).</summary>
public class LoginRateLimitTests : IClassFixture<DomoticaApiFactory>
{
    private readonly DomoticaApiFactory _factory;

    public LoginRateLimitTests(DomoticaApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Tras_10_intentos_en_un_minuto_se_responde_429()
    {
        var c = _factory.CreateClient();
        var codigos = new List<HttpStatusCode>();
        for (int i = 0; i < 12; i++)
            codigos.Add((await c.PostAsJsonAsync("api/auth/login", new LoginRequest { Username = "admin", Password = "prueba" + i })).StatusCode);

        Assert.All(codigos.Take(10), s => Assert.Equal(HttpStatusCode.Unauthorized, s));
        Assert.Equal(HttpStatusCode.TooManyRequests, codigos[^1]);
    }
}
