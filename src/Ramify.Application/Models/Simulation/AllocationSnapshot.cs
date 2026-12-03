#nullable enable
namespace Ramify.Application.Models.Simulation;

public sealed record AllocationSnapshot(
    string Id, 
    ulong Start, 
    int RequestedSize, 
    int AllocatedSize);
