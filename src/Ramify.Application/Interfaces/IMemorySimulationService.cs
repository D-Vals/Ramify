#nullable enable
using Ramify.Application.Models.Simulation;
namespace Ramify.Application.Interfaces;

public interface IMemorySimulationService
{
    SimulationSnapshot GetSnapshot();
    SimulationOperationResult Allocate(int requestedSize);
    SimulationOperationResult Free(ulong allocationId);
    SimulationSnapshot SetStrategy(AllocationStrategyType  strategy);
    SimulationSnapshot Reset();
}