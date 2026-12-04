#nullable enable

namespace Ramify.Application.Interfaces;

public interface IConfigurableSimulationSessionManager : ISimulationSessionManager
{
    Guid? Create(int capacity);
}