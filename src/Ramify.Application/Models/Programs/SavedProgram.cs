#nullable enable

using System;
using Ramify.Application.Models.Simulation;

namespace Ramify.Application.Models.Programs;

public sealed record SavedProgram(
    Guid Id,
    string Name,
    string Source,
    int Capacity,
    AllocationStrategyType Strategy,
    DateTimeOffset CreatedAt,
    DateTimeOffset ModifiedAt);