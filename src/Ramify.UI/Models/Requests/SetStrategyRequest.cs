#nullable enable
using Ramify.Application.Models.Simulation;

namespace Ramify.UI.Models.Requests;

public sealed record SetStrategyRequest(
    AllocationStrategyType Strategy
    );