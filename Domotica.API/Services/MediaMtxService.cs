using System.Text.Json;
using Domotica.Shared.Models;
using YamlDotNet.RepresentationModel;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using Microsoft.Extensions.Options;

namespace Domotica.API.Services;

public interface IMediaMtxService
{
    Task<bool> AddCameraSourceAsync(OnvifCameraDto camera);
    Task<bool> RemoveCameraSourceAsync(Guid cameraId);
    Task<bool> UpdateCameraSourceAsync(Guid cameraId, OnvifCameraDto camera);
}

public class MediaMtxService : IMediaMtxService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<MediaMtxService> _logger;
    private readonly IOptions<AppConfig> _appConfig;
    private readonly SemaphoreSlim _yamlLock = new(1, 1);

    public MediaMtxService(HttpClient httpClient, ILogger<MediaMtxService> logger, IOptions<AppConfig> appConfig)
    {
        _httpClient = httpClient;
        _logger = logger;
        _appConfig = appConfig;
    }

    public async Task<bool> AddCameraSourceAsync(OnvifCameraDto camera)
    {
        try
        {
            var pathName = camera.Id.ToString();
            var rtspUrl = $"rtsp://{camera.Username}:{camera.Password}@{camera.Host}:554/stream1";

            // Agregar a través de la API
            var payload = new
            {
                source = rtspUrl
            };

            var content = new StringContent(
                JsonSerializer.Serialize(payload),
                System.Text.Encoding.UTF8,
                "application/json"
            );

            var response = await _httpClient.PostAsync($"{_appConfig.Value.MediaMtxApiUrl}/config/paths/add/{pathName}", content);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("❌ Error al agregar fuente a MediaMTX: {StatusCode}", response.StatusCode);
                return false;
            }

            // Agregar también al archivo mediamtx.yml
            await AddCameraToYamlConfigAsync(pathName, rtspUrl, camera.Id);

            _logger.LogInformation("✅ Fuente de cámara agregada a MediaMTX: {CameraId}", camera.Id);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error agregando fuente de cámara a MediaMTX: {CameraId}", camera.Id);
            return false;
        }
    }

    public async Task<bool> RemoveCameraSourceAsync(Guid cameraId)
    {
        try
        {
            var pathName = cameraId.ToString();
            var response = await _httpClient.DeleteAsync($"{_appConfig.Value.MediaMtxApiUrl}/config/paths/delete/{pathName}");

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("❌ Error al eliminar fuente de MediaMTX: {StatusCode}", response.StatusCode);
                return false;
            }

            // Eliminar también del archivo mediamtx.yml
            await RemoveCameraFromYamlConfigAsync(pathName);

            _logger.LogInformation("✅ Fuente de cámara eliminada de MediaMTX: {CameraId}", cameraId);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error eliminando fuente de cámara de MediaMTX: {CameraId}", cameraId);
            return false;
        }
    }

    public async Task<bool> UpdateCameraSourceAsync(Guid cameraId, OnvifCameraDto camera)
    {
        try
        {
            var pathName = cameraId.ToString();
            var rtspUrl = $"rtsp://{camera.Username}:{camera.Password}@{camera.Host}:554/stream1";

            var payload = new
            {
                source = rtspUrl
            };

            var content = new StringContent(
                JsonSerializer.Serialize(payload),
                System.Text.Encoding.UTF8,
                "application/json"
            );

            var response = await _httpClient.PatchAsync($"{_appConfig.Value.MediaMtxApiUrl}/config/paths/replace/{pathName}", content);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("❌ Error al actualizar fuente en MediaMTX: {StatusCode}", response.StatusCode);
                return false;
            }

            // Actualizar también en el archivo mediamtx.yml
            await UpdateCameraInYamlConfigAsync(pathName, rtspUrl, camera.Name);

            _logger.LogInformation("✅ Fuente de cámara actualizada en MediaMTX: {CameraId}", cameraId);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error actualizando fuente de cámara en MediaMTX: {CameraId}", cameraId);
            return false;
        }
    }

    private async Task AddCameraToYamlConfigAsync(string pathName, string rtspUrl, Guid cameraId)
    {
        await _yamlLock.WaitAsync();
        try
        {
            await Task.Run(() =>
            {
                if (!File.Exists(_appConfig.Value.MediaMtxConfigPath))
                {
                    _logger.LogWarning("⚠️ Archivo mediamtx.yml no encontrado en {ConfigPath}", _appConfig.Value.MediaMtxConfigPath);
                    return;
                }

                // Cargar YAML
                var yaml = new YamlStream();
                using (var reader = new StreamReader(_appConfig.Value.MediaMtxConfigPath))
                {
                    yaml.Load(reader);
                }

                var root = (YamlMappingNode)yaml.Documents[0].RootNode;

                // Asegurar que existe "paths"
                if (!root.Children.ContainsKey("paths"))
                {
                    root.Add("paths", new YamlMappingNode());
                }

                var paths = (YamlMappingNode)root.Children[new YamlScalarNode("paths")];

                // Crear nuevo path
                var newPath = new YamlMappingNode
                {
                    { "source", rtspUrl }
                };

                paths.Add(cameraId.ToString(), newPath);

                // Guardar archivo
                using (var writer = new StreamWriter(_appConfig.Value.MediaMtxConfigPath))
                {
                    yaml.Save(writer, false);
                }

                Console.WriteLine("Path añadido correctamente.");
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error al agregar path a mediamtx.yml: {PathName}", pathName);
        }
        finally
        {
            _yamlLock.Release();
        }
    }

    private async Task RemoveCameraFromYamlConfigAsync(string pathName)
    {
        await _yamlLock.WaitAsync();
        try
        {
            await Task.Run(() =>
            {
                if (!File.Exists(_appConfig.Value.MediaMtxConfigPath))
                {
                    _logger.LogWarning("⚠️ Archivo mediamtx.yml no encontrado en {ConfigPath}", _appConfig.Value.MediaMtxConfigPath);
                    return;
                }

                var deserializer = new DeserializerBuilder()
                    .WithNamingConvention(CamelCaseNamingConvention.Instance)
                    .Build();

                var serializer = new SerializerBuilder()
                    .WithNamingConvention(CamelCaseNamingConvention.Instance)
                    .Build();

                // Leer el archivo YAML
                var yaml = File.ReadAllText(_appConfig.Value.MediaMtxConfigPath);
                var config = deserializer.Deserialize<dynamic>(yaml) as Dictionary<object, object> ?? new();

                // Obtener la sección de paths
                if (config.ContainsKey("paths"))
                {
                    var paths = config["paths"] as Dictionary<object, object>;
                    if (paths != null && paths.ContainsKey(pathName))
                    {
                        paths.Remove(pathName);
                        config["paths"] = paths;

                        // Guardar el archivo YAML actualizado
                        var updatedYaml = serializer.Serialize(config);
                        File.WriteAllText(_appConfig.Value.MediaMtxConfigPath, updatedYaml);

                                        _logger.LogInformation("✅ Path eliminado del archivo mediamtx.yml: {PathName}", pathName);
                                        }
                                    }
                                });
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "❌ Error al eliminar path de mediamtx.yml: {PathName}", pathName);
                            }
                            finally
                            {
                                _yamlLock.Release();
                            }
                        }

    private async Task UpdateCameraInYamlConfigAsync(string pathName, string rtspUrl, string cameraName)
    {
        await _yamlLock.WaitAsync();
        try
        {
            await Task.Run(() =>
            {
                if (!File.Exists(_appConfig.Value.MediaMtxConfigPath))
                {
                    _logger.LogWarning("⚠️ Archivo mediamtx.yml no encontrado en {ConfigPath}", _appConfig.Value.MediaMtxConfigPath);
                    return;
                }

                var deserializer = new DeserializerBuilder()
                    .WithNamingConvention(CamelCaseNamingConvention.Instance)
                    .Build();

                var serializer = new SerializerBuilder()
                    .WithNamingConvention(CamelCaseNamingConvention.Instance)
                    .Build();

                // Leer el archivo YAML
                var yaml = File.ReadAllText(_appConfig.Value.MediaMtxConfigPath);
                var config = deserializer.Deserialize<dynamic>(yaml) as Dictionary<object, object> ?? new();

                // Obtener o crear la sección de paths
                if (!config.ContainsKey("paths"))
                {
                    config["paths"] = new Dictionary<object, object>();
                }

                var paths = config["paths"] as Dictionary<object, object> ?? new();

                // Actualizar el path
                paths[pathName] = new Dictionary<object, object>
                {
                    { "source", rtspUrl },
                    { "sourceOnDemand", false },
                    { "description", cameraName }
                };

                config["paths"] = paths;

                // Guardar el archivo YAML actualizado
                var updatedYaml = serializer.Serialize(config);
                File.WriteAllText(_appConfig.Value.MediaMtxConfigPath, updatedYaml);

                _logger.LogInformation("✅ Path actualizado en el archivo mediamtx.yml: {PathName}", pathName);
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error al actualizar path en mediamtx.yml: {PathName}", pathName);
        }
        finally
        {
            _yamlLock.Release();
        }
    }
}
