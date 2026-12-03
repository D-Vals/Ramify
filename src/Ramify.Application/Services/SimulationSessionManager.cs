#nullable enable

using Ramify.Application.Interfaces;

namespace Ramify.Application.Services;

public sealed class SimulationSessionManager : ISimulationSessionManager
{
    private const int MaximumSessions = 32;
    private readonly object _sync = new();
    private readonly Dictionary<Guid, IMemorySimulationService> _sessions = [];

    public Guid? Create()
    {
        lock (_sync)
        {
            if (_sessions.Count >= MaximumSessions)
            {
                return null;
            }

            Guid id;
            do
            {
                id = Guid.NewGuid();
            }
            while (_sessions.ContainsKey(id));

            _sessions.Add(id, new MemorySimulationService());
            return id;
        }
    }

    public IMemorySimulationService? Get(Guid simulationId)
    {
        lock (_sync)
        {
            return _sessions.GetValueOrDefault(simulationId);
        }
    }

    public bool Delete(Guid simulationId)
    {
        lock (_sync)
        {
            // An operation that already obtained the service can finish using that reference.
            return _sessions.Remove(simulationId);
        }
    }
}
