#nullable enable
namespace Ramify.Application.Models.Simulation;

public sealed record MemoryRegionSnapshot(
    string Type, 
    ulong Start, 
    int Length);
