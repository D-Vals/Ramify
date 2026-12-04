#nullable enable

using Ramify.Application.Interfaces;
using Ramify.Application.Models.Programs;
using Ramify.Application.Models.Simulation;

namespace Ramify.Application.Services;

public sealed class SavedProgramService(ISavedProgramRepository repository, TimeProvider clock)
{
    public static SavedProgramContent? Validate(string? name, string? source, int capacity, int strategy)
    {
        if (name is null || name.Any(char.IsControl) || source is null || source.Length > 8192 ||
            capacity is not (64 or 256 or 1024 or 4096) || strategy is not (0 or 1)) return null;
        name = name.Trim();
        return name.Length is >= 1 and <= 80 ? new(name, source, capacity, (AllocationStrategyType)strategy) : null;
    }

    public Task<IReadOnlyList<SavedProgramSummary>> ListAsync(CancellationToken token) => repository.ListAsync(token);
    public Task<SavedProgram?> GetAsync(Guid id, CancellationToken token) => repository.GetAsync(id, token);
    public Task<bool> DeleteAsync(Guid id, CancellationToken token) => repository.DeleteAsync(id, token);

    public async Task<SavedProgram?> CreateAsync(SavedProgramContent content, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        var program = new SavedProgram(Guid.NewGuid(), content.Name, content.Source, content.Capacity,
            content.Strategy, now, now);
        return await repository.TryAddAsync(program, token) ? program : null;
    }

    public Task<SavedProgram?> UpdateAsync(Guid id, SavedProgramContent content, CancellationToken token) =>
        repository.UpdateAsync(id, content, clock.GetUtcNow(), token);
}
