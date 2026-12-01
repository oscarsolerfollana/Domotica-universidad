namespace Domotica.API.Services
{
    public class ZigbeePairingService
    {
        private readonly object _lock = new();
        private bool _isPairing;

        public bool IsPairing
        {
            get
            {
                lock (_lock)
                {
                    return _isPairing;
                }
            }
        }

        public void UpdatePairingState(bool state)
        {
            lock (_lock)
            {
                _isPairing = state;
            }
        }
    }
}
