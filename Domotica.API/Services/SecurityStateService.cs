using Domotica.API.Models;

namespace Domotica.API.Services
{
    public class SecurityStateService
    {
        private readonly SemaphoreSlim _semaphore = new(1, 1);
        private readonly ILogger<SecurityStateService> _logger;

        private SecurityState _currentState = new()
        {
            ActiveAlert = false,
            LastTriggered = null,
            TriggeredBy = null,
            Armed = false
        };

        public SecurityStateService(ILogger<SecurityStateService> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// Obtiene el estado actual (snapshot)
        /// </summary>
        public SecurityState GetCurrentState()
        {
            // Devuelve copia para evitar mutaciones externas
            return new SecurityState
            {
                ActiveAlert = _currentState.ActiveAlert,
                LastTriggered = _currentState.LastTriggered,
                TriggeredBy = _currentState.TriggeredBy,
                Armed = _currentState.Armed
            };
        }

        /// <summary>
        /// Activa la alerta
        /// </summary>
        public async Task TriggerAlertAsync(string triggeredBy)
        {
            await _semaphore.WaitAsync();
            try
            {
                if (_currentState.ActiveAlert)
                    return;

                _currentState.ActiveAlert = true;
                _currentState.LastTriggered = DateTime.UtcNow;
                _currentState.TriggeredBy = triggeredBy;

                _logger.LogWarning(
                    "🚨 Alerta activada por {TriggeredBy} a las {Time}",
                    triggeredBy,
                    _currentState.LastTriggered);
            }
            finally
            {
                _semaphore.Release();
            }
        }

        /// <summary>
        /// Establece el estado armado/desarmado del sistema
        /// </summary>
        public async Task SetArmedAsync(bool armed)
        {
            await _semaphore.WaitAsync();
            try
            {
                _currentState.Armed = armed;
                if (!armed)
                {
                    // Cuando se desarma, también se reinicia la alerta activa
                    _currentState.ActiveAlert = false;
                    _currentState.TriggeredBy = null;
                    _currentState.LastTriggered = null;
                }

                _logger.LogInformation("Estado armado actualizado: {Armed}", armed);
            }
            finally
            {
                _semaphore.Release();
            }
        }

        /// <summary>
        /// Desactiva la alerta
        /// </summary>
        public async Task ResetAlertAsync()
        {
            await _semaphore.WaitAsync();
            try
            {
                if (!_currentState.ActiveAlert)
                    return;

                _currentState.ActiveAlert = false;

                _logger.LogInformation("Alerta desactivada");
            }
            finally
            {
                _semaphore.Release();
            }
        }
    }
}
