#nullable enable

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ramify.Application.Interfaces;

namespace Ramify.Infrastructure.Programs;

public static class SavedProgramStorage
{
    public static void Register(IServiceCollection services, string? configuredPath, string webRoot)
    {
        services.AddDbContext<SavedProgramContext>(options =>
            options.UseSqlite(ConnectionString(configuredPath, webRoot)));
        services.AddScoped<ISavedProgramRepository, SavedProgramRepository>();
    }

    public static async Task MigrateAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SavedProgramContext>().Database.MigrateAsync();
    }

    public static bool IsBusy(Exception exception) =>
        (exception is DbUpdateException update ? update.InnerException : exception) is
            SqliteException { SqliteErrorCode: 5 or 6 };

    private static string ConnectionString(string? configuredPath, string webRoot)
    {
        var path = Path.GetFullPath(configuredPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ramify", "programs.db"));
        var relative = Path.GetRelativePath(Path.GetFullPath(webRoot), path);
        if (!Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException("Saved-program storage must be outside the static files directory.");

        RejectLinkedPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5, Pooling = false }.ToString();
    }

    private static void RejectLinkedPath(string path)
    {
        for (string? part = path; part is not null; part = Path.GetDirectoryName(part))
        {
            if ((File.Exists(part) || Directory.Exists(part)) &&
                (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Saved-program storage cannot use a linked path.");
        }
    }
}
