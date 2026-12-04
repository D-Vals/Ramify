#nullable enable

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Ramify.Application.Interfaces;
using Ramify.Application.Models.Programs;

namespace Ramify.Infrastructure.Programs;

internal sealed class SavedProgramRepository(SavedProgramContext database) : ISavedProgramRepository
{
    public async Task<IReadOnlyList<SavedProgramSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await database.Programs.AsNoTracking()
            .OrderByDescending(row => row.ModifiedAt).ThenBy(row => row.Id)
            .Select(row => new SavedProgramRow
            {
                Id = row.Id, Name = row.Name, Capacity = row.Capacity, Strategy = row.Strategy,
                CreatedAt = row.CreatedAt, ModifiedAt = row.ModifiedAt
            }).ToArrayAsync(cancellationToken);
        return Array.AsReadOnly(Array.ConvertAll(rows, row => row.ToSummary()));
    }

    public async Task<SavedProgram?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        (await database.Programs.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, cancellationToken))?.ToProgram();

    public async Task<bool> TryAddAsync(SavedProgram program, CancellationToken cancellationToken)
    {
        await database.Database.OpenConnectionAsync(cancellationToken);
        await using var transaction = BeginWrite();
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        if (await database.Programs.CountAsync(cancellationToken) >= 128) return false;
        var row = new SavedProgramRow
        {
            Id = program.Id, CreatedAt = program.CreatedAt.UtcTicks, ModifiedAt = program.ModifiedAt.UtcTicks
        };
        row.SetContent(new(program.Name, program.Source, program.Capacity, program.Strategy));
        database.Programs.Add(row);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<SavedProgram?> UpdateAsync(Guid id, SavedProgramContent content,
        DateTimeOffset modifiedAt, CancellationToken cancellationToken)
    {
        await database.Database.OpenConnectionAsync(cancellationToken);
        await using var transaction = BeginWrite();
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        var row = await database.Programs.SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (row is null) return null;
        row.SetContent(content);
        row.ModifiedAt = Math.Max(row.ModifiedAt, modifiedAt.UtcTicks);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return row.ToProgram();
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await database.Database.OpenConnectionAsync(cancellationToken);
        await using var transaction = BeginWrite();
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        var row = await database.Programs.SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (row is null) return false;
        database.Programs.Remove(row);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private SqliteTransaction BeginWrite() =>
        ((SqliteConnection)database.Database.GetDbConnection()).BeginTransaction(deferred: false);
}
