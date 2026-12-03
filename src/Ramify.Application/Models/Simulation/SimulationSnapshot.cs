#nullable enable
namespace Ramify.Application.Models.Simulation;

public sealed record SimulationSnapshot(
    int Capacity, 
    byte[] Bytes, 
    IReadOnlyList<MemoryRegionSnapshot> Regions, 
    IReadOnlyList<MemoryBlockSnapshot> Blocks, 
    IReadOnlyList<AllocationSnapshot>  Allocations, 
    AllocationStrategyType Strategy, 
    HeapStatistics Statistics);