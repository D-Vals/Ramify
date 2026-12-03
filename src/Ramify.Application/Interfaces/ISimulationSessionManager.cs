#nullable enable
namespace Ramify.Application.Interfaces;

public interface ISimulationSessionManager
{
    Guid? Create();
    IMemorySimulationService? Get(Guid simulationId);
    bool Delete(Guid simulationId);
}