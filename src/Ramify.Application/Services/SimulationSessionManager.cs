#nullable enable

using Ramify.Application.Interfaces;

namespace Ramify.Application.Services;

public sealed class SimulationSessionManager : IConfigurableSimulationSessionManager
{
    private const int MaximumSessions = 16;
    private static readonly TimeSpan InactivityLimit = TimeSpan.FromMinutes(30);
    private readonly object _sync = new();
    private readonly Dictionary<Guid, (IMemorySimulationService Simulation, long LastAccess)> _sessions = [];
    private readonly TimeProvider _clock;

    public SimulationSessionManager() : this(TimeProvider.System)
    {
    }

    internal SimulationSessionManager(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
    }

    public Guid? Create() => Create(4096);

    public Guid? Create(int capacity)
    {
        MemorySimulationService.ValidateCapacity(capacity);
        lock (_sync)
        {
            PruneExpired(_clock.GetTimestamp());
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

            _sessions.Add(id, (new MemorySimulationService(capacity), _clock.GetTimestamp()));
            return id;
        }
    }

    public IMemorySimulationService? Get(Guid simulationId)
    {
        lock (_sync)
        {
            long now = _clock.GetTimestamp();
            PruneExpired(now);
            if (!_sessions.TryGetValue(simulationId, out var session))
            {
                return null;
            }

            _sessions[simulationId] = (session.Simulation, now);
            return session.Simulation;
        }
    }

    public bool Delete(Guid simulationId)
    {
        lock (_sync)
        {
            PruneExpired(_clock.GetTimestamp());
            return _sessions.Remove(simulationId);
        }
    }

    private void PruneExpired(long now)
    {
        // Dictionary removal preserves its enumerator on .NET 10.
        foreach (var (id, session) in _sessions)
        {
            if (_clock.GetElapsedTime(session.LastAccess, now) >= InactivityLimit)
            {
                _sessions.Remove(id);
            }
        }
    }
}
