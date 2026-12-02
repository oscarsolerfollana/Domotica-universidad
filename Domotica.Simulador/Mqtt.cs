using System.Text;
using MQTTnet;
using MQTTnet.Protocol;

namespace Domotica.Simulador;

/// <summary>Cliente MQTT mínimo con reconexión automática.</summary>
public sealed class Mqtt : IAsyncDisposable
{
    private readonly IMqttClient _client;
    private readonly MqttClientOptions _opciones;
    private readonly string[] _suscripciones;
    private readonly CancellationTokenSource _cts = new();

    /// <summary>Se llama con (topic, payload) por cada mensaje recibido.</summary>
    public Func<string, string, Task>? OnMessage { get; set; }

    public bool Conectado => _client.IsConnected;

    public Mqtt(Opciones o, string clientId, params string[] suscripciones)
    {
        _suscripciones = suscripciones;
        _client = new MqttClientFactory().CreateMqttClient();
        var b = new MqttClientOptionsBuilder()
            .WithClientId(clientId)
            .WithTcpServer(o.MqttHost, o.MqttPort)
            .WithTimeout(TimeSpan.FromSeconds(3));
        if (!string.IsNullOrEmpty(o.MqttUser))
            b = b.WithCredentials(o.MqttUser, o.MqttPassword);
        _opciones = b.Build();

        _client.ApplicationMessageReceivedAsync += e =>
            OnMessage?.Invoke(e.ApplicationMessage.Topic, Encoding.UTF8.GetString(e.ApplicationMessage.Payload))
            ?? Task.CompletedTask;
        _client.ConnectedAsync += async _ =>
        {
            foreach (var s in _suscripciones)
                await _client.SubscribeAsync(s);
        };
        _client.DisconnectedAsync += async e =>
        {
            if (_cts.IsCancellationRequested || !e.ClientWasConnected) return;
            Console.WriteLine($"[MQTT] Conexión perdida ({e.Reason}). Reconectando…");
            _ = Task.Run(() => ConectarAsync(_cts.Token));
            await Task.CompletedTask;
        };
    }

    /// <summary>Conecta, reintentando cada <paramref name="pausaMs"/> ms hasta lograrlo.</summary>
    public async Task ConectarAsync(CancellationToken ct, int pausaMs = 250)
    {
        while (!ct.IsCancellationRequested && !_client.IsConnected)
        {
            try
            {
                await _client.ConnectAsync(_opciones, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                if (ex.Message.Contains("NotAuthorized", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("BadUserNameOrPassword", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("El bróker rechaza el usuario o la contraseña MQTT (revisa MQTT_USER y MQTT_PASSWORD).", ex);
                try { await Task.Delay(pausaMs, ct); } catch (OperationCanceledException) { }
            }
        }
    }

    public Task PublicarAsync(string topic, string payload, bool retener = false)
    {
        if (!_client.IsConnected) return Task.CompletedTask;
        var msg = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(retener)
            .Build();
        return _client.PublishAsync(msg, _cts.Token);
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_client.IsConnected)
        {
            try { await _client.DisconnectAsync(); } catch (Exception) { }
        }
        _client.Dispose();
    }
}
