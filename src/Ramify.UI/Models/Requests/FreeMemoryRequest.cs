#nullable enable
namespace Ramify.UI.Models.Requests;

public sealed record FreeMemoryRequest(
    string AllocationId
    );