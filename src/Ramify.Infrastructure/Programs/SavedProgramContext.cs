#nullable enable

using Microsoft.EntityFrameworkCore;
using Ramify.Application.Models.Programs;
using Ramify.Application.Models.Simulation;

namespace Ramify.Infrastructure.Programs;

internal sealed class SavedProgramContext(DbContextOptions<SavedProgramContext> options) : DbContext(options)
{
    internal DbSet<SavedProgramRow> Programs => Set<SavedProgramRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var program = modelBuilder.Entity<SavedProgramRow>();
        program.ToTable("SavedPrograms");
        program.HasKey(row => row.Id);
        program.Property(row => row.Name).HasMaxLength(80);
        program.Property(row => row.Source).HasMaxLength(8192);
        program.HasIndex(row => new { row.ModifiedAt, row.Id }).IsDescending(true, false);
    }
}

internal sealed class SavedProgramRow
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Source { get; set; } = "";
    public int Capacity { get; set; }
    public AllocationStrategyType Strategy { get; set; }
    public long CreatedAt { get; set; }
    public long ModifiedAt { get; set; }

    internal SavedProgram ToProgram() =>
        new(Id, Name, Source, Capacity, Strategy, new(CreatedAt, TimeSpan.Zero), new(ModifiedAt, TimeSpan.Zero));

    internal SavedProgramSummary ToSummary() =>
        new(Id, Name, Capacity, Strategy, new(CreatedAt, TimeSpan.Zero), new(ModifiedAt, TimeSpan.Zero));

    internal void SetContent(SavedProgramContent content)
    {
        Name = content.Name;
        Source = content.Source;
        Capacity = content.Capacity;
        Strategy = content.Strategy;
    }
}
