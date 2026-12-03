#nullable enable
namespace Ramify.UI.Models.Requests;

public sealed record AllocateMemoryRequest(
    int RequestedSize
    );