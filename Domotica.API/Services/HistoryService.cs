using System.Globalization;
using Domotica.API.Data;
using Domotica.API.Data.Entities;
using Domotica.Shared.Models;
using Microsoft.EntityFrameworkCore;

namespace Domotica.API.Services;

/// <summary>
/// Histórico de lecturas de los sensores (RF15): guarda los cambios de valor y permite consultarlos.
/// </summary>
public class HistoryService
{
    /// <summary>Máximo de puntos que se devuelven en una consulta; si hay más, se agrupan por intervalos.</summary>
    public const int MaxPoints = 1000;

    private readonly AppDbContext _db;

    public HistoryService(AppDbContext db) => _db = db;

    /// <summary>Convierte un valor de Zigbee2MQTT en número para las gráficas (booleanos y ON/OFF como 1/0).</summary>
    public static double? ToNumeric(object? value) => value switch
    {
        double d => d,
        float f => f,
        int i => i,
        long l => l,
        bool b => b ? 1 : 0,
        string s when s.Equals("ON", StringComparison.OrdinalIgnoreCase) => 1,
        string s when s.Equals("OFF", StringComparison.OrdinalIgnoreCase) => 0,
        string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
        _ => null
    };

    /// <summary>Series disponibles: cada propiedad de dispositivo que tiene al menos una lectura.</summary>
    public async Task<List<HistorySeriesDto>> GetSeriesAsync()
    {
        var series = await _db.PropertyReadings
            .GroupBy(r => new { r.DeviceId, r.PropertyName })
            .Select(g => new { g.Key.DeviceId, g.Key.PropertyName, Count = g.Count(), Last = g.Max(r => r.TimestampUtc) })
            .ToListAsync();

        var devices = await _db.ZigbeeDevices.AsNoTracking().ToDictionaryAsync(d => d.IeeeAddress, d => d.FriendlyName);
        var props = await _db.DeviceProperties.AsNoTracking().Include(p => p.Settings).ToListAsync();

        return series.Select(s =>
        {
            var p = props.FirstOrDefault(x => x.DeviceId == s.DeviceId && x.PropertyName == s.PropertyName);
            return new HistorySeriesDto
            {
                DeviceId = s.DeviceId,
                DeviceName = devices.GetValueOrDefault(s.DeviceId, s.DeviceId),
                PropertyName = s.PropertyName,
                Label = p?.Settings?.CustomLabel ?? p?.Label ?? s.PropertyName,
                Unit = p?.Unit,
                Count = s.Count,
                LastUtc = s.Last
            };
        })
        .OrderBy(s => s.DeviceName).ThenBy(s => s.Label)
        .ToList();
    }

    /// <summary>
    /// Lecturas de una propiedad entre dos fechas. Si hay más de <see cref="MaxPoints"/>, los valores numéricos
    /// se agrupan en intervalos iguales y se devuelve la media de cada uno.
    /// </summary>
    public async Task<HistoryResultDto> GetReadingsAsync(string deviceId, string propertyName, DateTime fromUtc, DateTime toUtc)
    {
        var lecturas = await _db.PropertyReadings.AsNoTracking()
            .Where(r => r.DeviceId == deviceId && r.PropertyName == propertyName
                        && r.TimestampUtc >= fromUtc && r.TimestampUtc <= toUtc)
            .OrderBy(r => r.TimestampUtc)
            .Select(r => new HistoryPointDto { TimestampUtc = r.TimestampUtc, Value = r.Value, NumericValue = r.NumericValue })
            .ToListAsync();

        var numericos = lecturas.Where(p => p.NumericValue.HasValue).Select(p => p.NumericValue!.Value).ToList();

        return new HistoryResultDto
        {
            DeviceId = deviceId,
            PropertyName = propertyName,
            FromUtc = fromUtc,
            ToUtc = toUtc,
            Min = numericos.Count > 0 ? numericos.Min() : null,
            Max = numericos.Count > 0 ? numericos.Max() : null,
            Average = numericos.Count > 0 ? Math.Round(numericos.Average(), 2) : null,
            Points = lecturas.Count > MaxPoints ? Reducir(lecturas, fromUtc, toUtc) : lecturas
        };
    }

    /// <summary>Agrupa las lecturas en <see cref="MaxPoints"/> intervalos y devuelve la media de cada uno.</summary>
    public static List<HistoryPointDto> Reducir(List<HistoryPointDto> lecturas, DateTime fromUtc, DateTime toUtc)
    {
        var ancho = (toUtc - fromUtc).Ticks / MaxPoints + 1;
        return lecturas
            .GroupBy(p => (p.TimestampUtc - fromUtc).Ticks / ancho)
            .Select(g =>
            {
                var nums = g.Where(p => p.NumericValue.HasValue).Select(p => p.NumericValue!.Value).ToList();
                if (nums.Count == 0) return g.Last();
                var media = Math.Round(nums.Average(), 2);
                return new HistoryPointDto
                {
                    TimestampUtc = new DateTime(fromUtc.Ticks + g.Key * ancho + ancho / 2, DateTimeKind.Utc),
                    NumericValue = media,
                    Value = media.ToString(CultureInfo.InvariantCulture)
                };
            })
            .ToList();
    }

    /// <summary>Borra las lecturas anteriores a <paramref name="beforeUtc"/>. Devuelve cuántas se han borrado.</summary>
    public Task<int> PurgeAsync(DateTime beforeUtc) =>
        _db.PropertyReadings.Where(r => r.TimestampUtc < beforeUtc).ExecuteDeleteAsync();
}

/// <summary>Borra una vez al día las lecturas más antiguas que el periodo de retención.</summary>
public class HistoryCleanupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<HistoryCleanupService> _logger;
    private readonly TimeSpan _retencion;

    public HistoryCleanupService(IServiceScopeFactory scopes, IConfiguration config, ILogger<HistoryCleanupService> logger)
    {
        _scopes = scopes;
        _logger = logger;
        _retencion = TimeSpan.FromDays(config.GetValue("AppConfig:HistoryRetentionDays", 365));
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1));
        do
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var borradas = await scope.ServiceProvider.GetRequiredService<HistoryService>()
                    .PurgeAsync(DateTime.UtcNow - _retencion);
                if (borradas > 0)
                    _logger.LogInformation("Histórico: {Count} lecturas antiguas borradas", borradas);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "No se pudo limpiar el histórico");
            }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }
}
