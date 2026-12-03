#nullable enable

namespace Ramify.UI.Models.Responses;

internal sealed record SimulationApiError(string ErrorCode)
{
    public static SimulationApiError InvalidRequest { get; } = new("INVALID_REQUEST");
    public static SimulationApiError SimulationNotFound { get; } = new("SIMULATION_NOT_FOUND");
    public static SimulationApiError SessionLimitReached { get; } = new("SIMULATION_LIMIT_REACHED");
    public static SimulationApiError InternalError { get; } = new("INTERNAL_ERROR");
}
