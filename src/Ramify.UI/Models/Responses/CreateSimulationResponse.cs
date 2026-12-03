using Ramify.Application.Models.Simulation;
namespace Ramify.UI.Models.Responses;

public sealed record CreateSimulationResponse(
    Guid SimulationId,
    SimulationSnapshot Snapshot
    );