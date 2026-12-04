#nullable enable

namespace Ramify.UI.Models.Requests;

public sealed record SaveProgramRequest(
    string Name,
    string Source,
    int Capacity,
    int Strategy);