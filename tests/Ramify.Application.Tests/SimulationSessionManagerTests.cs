#nullable enable

using System.Collections.Concurrent;
using Ramify.Application.Interfaces;
using Ramify.Application.Services;

namespace Ramify.Application.Tests;

public class SimulationSessionManagerTests
{
    [Fact]
    public void CreateRegistersIndependentSimulationsWithUniqueIds()
    {
        ISimulationSessionManager manager = new SimulationSessionManager();
        Guid firstId = Assert.IsType<Guid>(manager.Create());
        Guid secondId = Assert.IsType<Guid>(manager.Create());

        Assert.NotEqual(Guid.Empty, firstId);
        Assert.NotEqual(firstId, secondId);
        var first = Assert.IsAssignableFrom<IMemorySimulationService>(manager.Get(firstId));
        var second = Assert.IsAssignableFrom<IMemorySimulationService>(manager.Get(secondId));
        Assert.True(first.Allocate(128).Success);
        Assert.Single(first.GetSnapshot().Allocations);
        Assert.Empty(second.GetSnapshot().Allocations);
        Assert.Same(first, manager.Get(firstId));
    }

    [Fact]
    public void DeletePreventsFutureLookupsAndAllowsAlreadyAcquiredOperationsToFinish()
    {
        ISimulationSessionManager manager = new SimulationSessionManager();
        Assert.Null(manager.Get(Guid.Empty));
        Assert.False(manager.Delete(Guid.Empty));
        Guid id = Assert.IsType<Guid>(manager.Create());
        var acquired = Assert.IsAssignableFrom<IMemorySimulationService>(manager.Get(id));

        Assert.True(manager.Delete(id));

        Assert.Null(manager.Get(id));
        Assert.False(manager.Delete(id));
        Assert.True(acquired.Allocate(64).Success);
        Assert.Null(manager.Get(id));
    }

    [Fact]
    public void ConcurrentCreationRespectsTheLimitAndDeletionFreesASlot()
    {
        ISimulationSessionManager manager = new SimulationSessionManager();
        var results = new Guid?[96];
        Parallel.For(0, results.Length, index => results[index] = manager.Create());

        Guid[] ids = results.OfType<Guid>().ToArray();
        Assert.Equal(16, ids.Length);
        Assert.Equal(16, ids.Distinct().Count());
        Assert.All(ids, id => Assert.NotNull(manager.Get(id)));
        Assert.Null(manager.Create());

        Assert.True(manager.Delete(ids[0]));
        Guid replacement = Assert.IsType<Guid>(manager.Create());
        Assert.DoesNotContain(replacement, ids);
        Assert.Null(manager.Get(ids[0]));
        Assert.NotNull(manager.Get(replacement));
        Assert.Null(manager.Create());
    }

    [Fact]
    public void ConcurrentDeletionAndCreationKeepTheRegistryConsistent()
    {
        ISimulationSessionManager manager = new SimulationSessionManager();
        Guid[] original = Enumerable.Range(0, 16).Select(_ => Assert.IsType<Guid>(manager.Create())).ToArray();
        var created = new ConcurrentBag<Guid>();

        Parallel.For(0, 48, index =>
        {
            if (index % 3 == 0)
            {
                Assert.True(manager.Delete(original[index / 3]));
            }
            else if (manager.Create() is Guid id)
            {
                created.Add(id);
            }
        });

        Assert.All(original, id => Assert.Null(manager.Get(id)));
        Assert.All(created, id => Assert.NotNull(manager.Get(id)));
        Assert.Equal(created.Count, created.Distinct().Count());
        Assert.InRange(created.Count, 0, 16);
        for (int remaining = created.Count; remaining < 16; remaining++)
        {
            Assert.NotNull(manager.Create());
        }
        Assert.Null(manager.Create());
    }

    [Fact]
    public void SuccessfulConcurrentLookupsRefreshActivityAndExpiredReferencesRemainUsable()
    {
        var clock = new ManualClock();
        var manager = new SimulationSessionManager(clock);
        Guid id = Assert.IsType<Guid>(manager.Create(64));
        var acquired = Assert.IsAssignableFrom<IMemorySimulationService>(manager.Get(id));
        clock.Advance(TimeSpan.FromMinutes(29));
        Parallel.For(0, 48, _ => Assert.Same(acquired, manager.Get(id)));
        clock.Advance(TimeSpan.FromMinutes(29));
        Assert.Null(manager.Get(Guid.Empty));
        clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Null(manager.Get(id));
        Assert.False(manager.Delete(id));
        Assert.True(acquired.Allocate(32).Success);
        Assert.Null(manager.Get(id));
    }

    [Fact]
    public void ExpiryReclaimsSlotsBeforeConcurrentAdmissionAndKeepsRefreshedSessions()
    {
        var clock = new ManualClock();
        var manager = new SimulationSessionManager(clock);
        var original = Enumerable.Range(0, 16).Select(_ => Assert.IsType<Guid>(manager.Create(64))).ToArray();
        Assert.Null(manager.Create());
        Assert.Throws<ArgumentOutOfRangeException>(() => manager.Create(128));
        clock.Advance(TimeSpan.FromMinutes(29));
        Assert.NotNull(manager.Get(original[0]));
        clock.Advance(TimeSpan.FromMinutes(1));
        var created = new Guid?[64];

        Parallel.For(0, created.Length, index => created[index] = manager.Create(256));

        Assert.Equal(15, created.OfType<Guid>().Distinct().Count());
        Assert.NotNull(manager.Get(original[0]));
        Assert.All(original.Skip(1), id => Assert.Null(manager.Get(id)));
        Assert.Null(manager.Create());
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);
        public void Advance(TimeSpan duration) => Interlocked.Add(ref _timestamp, duration.Ticks);
    }
}
