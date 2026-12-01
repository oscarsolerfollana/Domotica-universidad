namespace Domotica.API.Services
{
    public enum HomeMode
    {
        Normal,
        Away,
        Night,
        Vacation
    }

    public class HomeModeService
    {
        private readonly IDeviceEventBus _eventBus;
        private HomeMode _currentMode = HomeMode.Normal;

        public HomeModeService(IDeviceEventBus eventBus)
        {
            _eventBus = eventBus;
        }

        public HomeMode GetCurrentMode() => _currentMode;

        public async Task SetModeAsync(HomeMode newMode)
        {
            var old = _currentMode;
            if (old == newMode) return;
            _currentMode = newMode;
            await _eventBus.PublishHomeModeAsync(new HomeModeChangedEvent(old, newMode, DateTime.UtcNow));
        }
    }
}
