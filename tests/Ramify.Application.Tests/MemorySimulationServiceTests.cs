#nullable enable

using System.Globalization;
using System.Reflection;
using Ramify.Application.Interfaces;
using Ramify.Application.Models.Simulation;
using Ramify.Application.Services;
using Ramify.Domain.Allocation;
using Ramify.Domain.Memory;

namespace Ramify.Application.Tests;

public class MemorySimulationServiceTests
{
    [Theory]
    [InlineData(64, 4, 12, 32, 16)]
    [InlineData(256, 16, 48, 128, 64)]
    [InlineData(1024, 64, 192, 512, 256)]
    [InlineData(4096, 256, 768, 2048, 1024)]
    public void ConfiguredLayoutsPartitionMemoryAndPreserveHeapInvariants(int capacity, int reserved, int statics, int heap, int stack)
    {
        var service = new MemorySimulationService(capacity);
        var initial = service.GetSnapshot();
        Assert.Equal(new byte[capacity], initial.Bytes);
        Assert.Equal(new MemoryRegionSnapshot[]
        {
            new("Reserved", 0, reserved), new("Static", (ulong)reserved, statics),
            new("Heap", (ulong)(reserved + statics), heap), new("Stack", (ulong)(capacity - stack), stack)
        }, initial.Regions);
        Assert.Equal(new HeapStatistics(heap, 0, heap, heap, 0), initial.Statistics);
        Assert.True(service.Allocate(heap / 2).Success);
        Assert.True(service.Allocate(heap / 2).Success);
        Assert.False(service.Allocate(1).Success);
        Assert.True(service.Free(1).Success);
        Assert.Equal(initial.Blocks, service.Free(2).Snapshot.Blocks);
        service.SetStrategy(AllocationStrategyType.BestFit);
        var reset = service.Reset();
        Assert.Equal(capacity, reset.Capacity);
        Assert.Equal(AllocationStrategyType.BestFit, reset.Strategy);
        Assert.Equal("3", Assert.Single(service.Allocate(heap).Snapshot.Allocations).Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(128)]
    [InlineData(8192)]
    public void UnsupportedCapacitiesAreRejected(int capacity) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemorySimulationService(capacity));

    [Fact]
    public void DefaultSnapshotContainsZeroedMemoryAndTheDefaultFreeHeap()
    {
        IMemorySimulationService service = new MemorySimulationService();
        SimulationSnapshot snapshot = service.GetSnapshot();
        MemoryRegionSnapshot[] regions =
        [
            new("Reserved", 0, 256),
            new("Static", 256, 768),
            new("Heap", 1024, 2048),
            new("Stack", 3072, 1024)
        ];

        Assert.Equal(4096, snapshot.Capacity);
        Assert.Equal(new byte[4096], snapshot.Bytes);
        Assert.Equal(regions, snapshot.Regions);
        Assert.Equal(AllocationStrategyType.FirstFit, snapshot.Strategy);
        Assert.Empty(snapshot.Allocations);
        Assert.Equal(new MemoryBlockSnapshot(1024, 2048, null), Assert.Single(snapshot.Blocks));
        Assert.Equal(new HeapStatistics(2048, 0, 2048, 2048, 0), snapshot.Statistics);
    }

    [Fact]
    public void AllocateAndFreeReturnConsistentSnapshotsAndAccurateStatistics()
    {
        IMemorySimulationService service = new MemorySimulationService();
        SimulationOperationResult first = service.Allocate(100);
        Assert.True(first.Success);
        Assert.Null(first.ErrorCode);
        Assert.Equal(new AllocationSnapshot("1", 1024, 100, 100), Assert.Single(first.Snapshot.Allocations));
        Assert.Equal(new MemoryBlockSnapshot(1024, 100, "1"), first.Snapshot.Blocks[0]);
        Assert.Equal(new HeapStatistics(2048, 100, 1948, 1948, 1), first.Snapshot.Statistics);
        Assert.True(service.Allocate(200).Success);

        SimulationOperationResult released = service.Free(1);

        Assert.True(released.Success);
        Assert.Null(released.ErrorCode);
        Assert.Equal(new AllocationSnapshot("2", 1124, 200, 200), Assert.Single(released.Snapshot.Allocations));
        Assert.Equal(new MemoryBlockSnapshot(1024, 100, null), released.Snapshot.Blocks[0]);
        Assert.Equal(new HeapStatistics(2048, 200, 1848, 1748, 1), released.Snapshot.Statistics);
        AssertConsistentHeap(released.Snapshot);
    }

    [Fact]
    public void InsufficientContiguousMemoryReturnsUnchangedState()
    {
        IMemorySimulationService service = new MemorySimulationService();
        Assert.True(service.Allocate(500).Success);
        Assert.True(service.Allocate(1000).Success);
        SimulationSnapshot before = service.Free(1).Snapshot;
        Assert.Equal(new HeapStatistics(2048, 1000, 1048, 548, 1), before.Statistics);

        SimulationOperationResult result = service.Allocate(600);

        Assert.False(result.Success);
        Assert.Equal("INSUFFICIENT_MEMORY", result.ErrorCode);
        AssertSameState(before, result.Snapshot);
        AssertSameState(before, service.GetSnapshot());
        Assert.Contains(service.Allocate(500).Snapshot.Allocations, allocation => allocation.Id == "3");
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(1UL)]
    [InlineData(ulong.MaxValue)]
    public void ZeroUnknownAndPreviouslyReleasedIdsReturnUnchangedState(ulong id)
    {
        IMemorySimulationService service = new MemorySimulationService();
        Assert.True(service.Allocate(8).Success);
        Assert.True(service.Allocate(16).Success);
        SimulationOperationResult release = service.Free(1);
        Assert.True(release.Success);

        SimulationOperationResult result = service.Free(id);

        Assert.False(result.Success);
        Assert.Equal("ALLOCATION_NOT_FOUND", result.ErrorCode);
        AssertSameState(release.Snapshot, result.Snapshot);
        AssertSameState(release.Snapshot, service.GetSnapshot());
    }

    [Fact]
    public void SwitchingStrategiesUsesDifferentHolesWithoutLosingAllocationsOrIds()
    {
        IMemorySimulationService service = new MemorySimulationService();
        foreach (int size in new[] { 300, 100, 150, 100 })
        {
            Assert.True(service.Allocate(size).Success);
        }
        Assert.True(service.Free(1).Success);
        SimulationSnapshot before = service.Free(3).Snapshot;

        SimulationSnapshot bestFit = service.SetStrategy(AllocationStrategyType.BestFit);
        Assert.Equal(AllocationStrategyType.BestFit, bestFit.Strategy);
        AssertSameState(before with { Strategy = AllocationStrategyType.BestFit }, bestFit);
        SimulationOperationResult bestAllocation = service.Allocate(120);
        Assert.True(bestAllocation.Success);
        Assert.Contains(new AllocationSnapshot("5", 1424, 120, 120), bestAllocation.Snapshot.Allocations);

        SimulationSnapshot firstFit = service.SetStrategy(AllocationStrategyType.FirstFit);
        Assert.Equal(AllocationStrategyType.FirstFit, firstFit.Strategy);
        Assert.Equal(bestAllocation.Snapshot.Allocations, firstFit.Allocations);
        SimulationOperationResult firstAllocation = service.Allocate(120);
        Assert.True(firstAllocation.Success);
        Assert.Contains(new AllocationSnapshot("6", 1024, 120, 120), firstAllocation.Snapshot.Allocations);
    }

    [Fact]
    public void ResetClearsBytesAndAllocationsButKeepsStrategyAndNextIdentity()
    {
        var service = new MemorySimulationService();
        // Seed physical memory without adding a write operation to the public contract.
        GetPrivateField<IPhysicalMemory>(service, "_memory").WriteByte(1024, 0xA5);
        service.SetStrategy(AllocationStrategyType.BestFit);
        SimulationSnapshot before = service.Allocate(8).Snapshot;
        Assert.Equal(0xA5, before.Bytes[1024]);
        Assert.Equal("1", Assert.Single(before.Allocations).Id);

        SimulationSnapshot reset = service.Reset();

        Assert.Equal(new byte[4096], reset.Bytes);
        Assert.Empty(reset.Allocations);
        Assert.Equal(new MemoryBlockSnapshot(1024, 2048, null), Assert.Single(reset.Blocks));
        Assert.Equal(new HeapStatistics(2048, 0, 2048, 2048, 0), reset.Statistics);
        Assert.Equal(AllocationStrategyType.BestFit, reset.Strategy);
        Assert.Equal(0xA5, before.Bytes[1024]);
        Assert.Equal("2", Assert.Single(service.Allocate(8).Snapshot.Allocations).Id);
    }

    [Fact]
    public void SnapshotsAreIsolatedFromConsumerChangesAndLaterOperations()
    {
        IMemorySimulationService service = new MemorySimulationService();
        SimulationSnapshot before = service.Allocate(16).Snapshot;
        before.Bytes[1024] = 99;
        Assert.Throws<NotSupportedException>(() => Assert.IsAssignableFrom<IList<MemoryRegionSnapshot>>(before.Regions).Clear());
        Assert.Throws<NotSupportedException>(() => Assert.IsAssignableFrom<IList<MemoryBlockSnapshot>>(before.Blocks).Clear());
        Assert.Throws<NotSupportedException>(() => Assert.IsAssignableFrom<IList<AllocationSnapshot>>(before.Allocations).Clear());

        SimulationSnapshot after = service.Free(1).Snapshot;
        service.SetStrategy(AllocationStrategyType.BestFit);
        service.Reset();

        Assert.NotSame(before.Bytes, after.Bytes);
        Assert.Equal(new byte[4096], after.Bytes);
        Assert.Equal(99, before.Bytes[1024]);
        Assert.Equal(new AllocationSnapshot("1", 1024, 16, 16), Assert.Single(before.Allocations));
        Assert.Equal(new MemoryBlockSnapshot(1024, 16, "1"), before.Blocks[0]);
        Assert.Equal(AllocationStrategyType.FirstFit, before.Strategy);
        Assert.Equal(new HeapStatistics(2048, 16, 2032, 2032, 1), before.Statistics);
        Assert.Empty(after.Allocations);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonpositiveAllocationSizesAreRejectedWithoutChangingState(int size)
    {
        IMemorySimulationService service = new MemorySimulationService();
        SimulationSnapshot before = service.GetSnapshot();

        Assert.Throws<ArgumentOutOfRangeException>(() => service.Allocate(size));

        AssertSameState(before, service.GetSnapshot());
    }

    [Fact]
    public void UndefinedStrategyIsRejectedWithoutChangingState()
    {
        IMemorySimulationService service = new MemorySimulationService();
        SimulationSnapshot before = service.SetStrategy(AllocationStrategyType.BestFit);

        Assert.Throws<ArgumentOutOfRangeException>(() => service.SetStrategy((AllocationStrategyType)99));

        AssertSameState(before, service.GetSnapshot());
    }

    [Fact]
    public void AllocationIdsRoundTripAsDecimalStringsBeyondJavaScriptIntegerPrecision()
    {
        var service = new MemorySimulationService();
        // Reach a wide identity without billions of allocations or a production test hook.
        IHeapAllocator heap = GetPrivateField<IHeapAllocator>(service, "_heap");
        FieldInfo? counter = typeof(HeapAllocator).GetField("_lastAllocationId", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(counter);
        counter.SetValue(heap, ulong.MaxValue - 1);

        SimulationOperationResult result = service.Allocate(1);

        Assert.True(result.Success);
        string id = Assert.Single(result.Snapshot.Allocations).Id;
        Assert.Equal("18446744073709551615", id);
        Assert.Equal(id, result.Snapshot.Blocks[0].AllocationId);
        Assert.True(service.Free(ulong.Parse(id, CultureInfo.InvariantCulture)).Success);
    }

    [Fact]
    public async Task ConcurrentOperationsReturnSnapshotsOfTheirOwnAtomicTransitions()
    {
        const int count = 32;
        IMemorySimulationService service = new MemorySimulationService();
        SimulationOperationResult[] allocations = await Task.WhenAll(
            Enumerable.Range(0, count).Select(_ => Task.Run(() => service.Allocate(8))));
        Assert.Equal(Enumerable.Range(1, count), allocations.Select(result => result.Snapshot.Statistics.AllocationCount).Order());
        foreach (SimulationOperationResult result in allocations)
        {
            Assert.True(result.Success);
            int activeCount = result.Snapshot.Statistics.AllocationCount;
            Assert.Contains(result.Snapshot.Allocations, allocation => allocation.Id == activeCount.ToString(CultureInfo.InvariantCulture));
            AssertConsistentHeap(result.Snapshot);
        }

        await AssertConcurrentFrees(service, count);
    }

    private static async Task AssertConcurrentFrees(IMemorySimulationService service, int count)
    {
        var operations = await Task.WhenAll(Enumerable.Range(1, count).Select(id =>
            Task.Run(() => (Id: id.ToString(CultureInfo.InvariantCulture), Result: service.Free((ulong)id)))));
        Assert.Equal(Enumerable.Range(0, count), operations.Select(operation => operation.Result.Snapshot.Statistics.AllocationCount).Order());
        foreach (var operation in operations)
        {
            Assert.True(operation.Result.Success);
            Assert.DoesNotContain(operation.Result.Snapshot.Allocations, allocation => allocation.Id == operation.Id);
            AssertConsistentHeap(operation.Result.Snapshot);
        }
        Assert.Equal(new HeapStatistics(2048, 0, 2048, 2048, 0), service.GetSnapshot().Statistics);
    }

    private static void AssertConsistentHeap(SimulationSnapshot snapshot)
    {
        var allocations = snapshot.Allocations.ToDictionary(allocation => allocation.Id);
        ulong next = 1024;
        int freeBytes = 0;
        int largest = 0;
        foreach (MemoryBlockSnapshot block in snapshot.Blocks)
        {
            Assert.Equal(next, block.Start);
            Assert.True(block.Length > 0);
            if (block.AllocationId is { } id)
            {
                Assert.True(allocations.Remove(id, out AllocationSnapshot? allocation));
                Assert.Equal(new AllocationSnapshot(id, block.Start, block.Length, block.Length), allocation);
            }
            else
            {
                freeBytes += block.Length;
                largest = Math.Max(largest, block.Length);
            }
            next += (ulong)block.Length;
        }

        Assert.Equal(3072UL, next);
        Assert.Empty(allocations);
        Assert.Equal(new HeapStatistics(2048, 2048 - freeBytes, freeBytes, largest, snapshot.Allocations.Count), snapshot.Statistics);
    }

    private static void AssertSameState(SimulationSnapshot expected, SimulationSnapshot actual)
    {
        Assert.Equal(expected.Capacity, actual.Capacity);
        Assert.Equal(expected.Bytes, actual.Bytes);
        Assert.Equal(expected.Regions, actual.Regions);
        Assert.Equal(expected.Blocks, actual.Blocks);
        Assert.Equal(expected.Allocations, actual.Allocations);
        Assert.Equal(expected.Strategy, actual.Strategy);
        Assert.Equal(expected.Statistics, actual.Statistics);
    }

    private static T GetPrivateField<T>(MemorySimulationService service, string name)
    {
        FieldInfo? field = typeof(MemorySimulationService).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return Assert.IsAssignableFrom<T>(field.GetValue(service));
    }
}
