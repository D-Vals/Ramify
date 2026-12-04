#nullable enable

using System;
using Ramify.Application.Models.Simulation;

namespace Ramify.Application.Models.Programs;

public sealed record SavedProgramSummary(
    Guid Id,
    string Name,
    int Capacity,
    AllocationStrategyType Strategy,
    DateTimeOffset CreatedAt,
    DateTimeOffset ModifiedAt);