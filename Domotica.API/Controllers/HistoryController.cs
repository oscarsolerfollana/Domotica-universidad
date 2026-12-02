using Domotica.API.Services;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.Mvc;

namespace Domotica.API.Controllers
{
    /// <summary>Consulta del histórico de lecturas (RF15).</summary>
    [ApiController]
    [Route("api/history")]
    public class HistoryController : ControllerBase
    {
        private readonly HistoryService _history;

        public HistoryController(HistoryService history) => _history = history;

        /// <summary>Propiedades que tienen lecturas guardadas.</summary>
        [HttpGet("series")]
        public Task<List<HistorySeriesDto>> GetSeries() => _history.GetSeriesAsync();

        /// <summary>Lecturas de una propiedad. Por defecto, las de las últimas 24 horas.</summary>
        [HttpGet("{deviceId}/{propertyName}")]
        public async Task<ActionResult<HistoryResultDto>> GetReadings(
            string deviceId, string propertyName, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            var hasta = (to ?? DateTime.UtcNow).ToUniversalTime();
            var desde = (from ?? hasta.AddHours(-24)).ToUniversalTime();
            if (desde >= hasta)
                return ValidationProblem("La fecha inicial debe ser anterior a la final.");

            return await _history.GetReadingsAsync(deviceId, propertyName, desde, hasta);
        }
    }
}
