#nullable enable
namespace Ramify.Application.Models.Simulation;

public sealed record MemoryBlockSnapshot(
    ulong Start, 
    int Length, 
    string? AllocationId);