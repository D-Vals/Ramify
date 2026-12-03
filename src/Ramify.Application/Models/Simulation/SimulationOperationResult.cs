#nullable enable
namespace Ramify.Application.Models.Simulation;

public sealed record SimulationOperationResult(
    bool Success, 
    string? ErrorCode, 
    SimulationSnapshot Snapshot);