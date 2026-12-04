#nullable enable

using Ramify.Application.Models.Simulation;

namespace Ramify.Application.Models.Programs;

public sealed record SavedProgramContent(
    string Name,
    string Source,
    int Capacity,
    AllocationStrategyType Strategy);