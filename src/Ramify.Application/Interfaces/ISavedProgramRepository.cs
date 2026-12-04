#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Ramify.Application.Models.Programs;

namespace Ramify.Application.Interfaces;

public interface ISavedProgramRepository
{
    Task<IReadOnlyList<SavedProgramSummary>> ListAsync(
        CancellationToken cancellationToken);

    Task<SavedProgram?> GetAsync(
        Guid id, CancellationToken cancellationToken);

    Task<bool> TryAddAsync(
        SavedProgram program, CancellationToken cancellationToken);

    Task<SavedProgram?> UpdateAsync(
        Guid id, SavedProgramContent content,
        DateTimeOffset modifiedAt, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(
        Guid id, CancellationToken cancellationToken);
}