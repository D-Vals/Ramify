#nullable enable

using System.Reflection;
using Ramify.Domain.Allocation;
using Ramify.Domain.Allocation.Strategies;
using Ramify.Domain.Memory;

namespace Ramify.Domain.Tests.Allocation;

public class HeapAllocatorTests
{
    [Fact]
    public void InitialPartitionUsesTheDefaultHeapRegion()
    {
        IHeapAllocator allocator = new HeapAllocator(new MemoryLayout(), new FirstFitStrategy());

        Assert.Equal(new MemoryBlock(1024, 2048), Assert.Single(allocator.Blocks));
        Assert.Empty(allocator.Allocations);
    }

    [Fact]
    public void AllocatingFromACustomHeapSplitsThenUsesTheExactRemainder()
    {
        IHeapAllocator allocator = CreateAllocator();
        Assert.Equal(new MemoryBlock(3, 12), Assert.Single(allocator.Blocks));

        var first = Assert.IsType<AllocationRecord>(allocator.Allocate(5));
        Assert.Equal(new AllocationRecord(1, 3, 5, 5, MemoryRegionType.Heap), first);
        Assert.Equal(new MemoryBlock[] { new(3, 5, 1), new(8, 7) }, allocator.Blocks);
        Assert.Same(first, Assert.Single(allocator.Allocations));

        var second = Assert.IsType<AllocationRecord>(allocator.Allocate(7));
        Assert.Equal(new AllocationRecord(2, 8, 7, 7, MemoryRegionType.Heap), second);
        Assert.Equal(new MemoryBlock[] { new(3, 5, 1), new(8, 7, 2) }, allocator.Blocks);
        AssertPartition(allocator, 12);
    }

    [Theory]
    [InlineData(false, 3UL)]
    [InlineData(true, 12UL)]
    public void InjectedStrategyDeterminesWhichHoleIsUsed(bool bestFit, ulong expectedStart)
    {
        IHeapAllocator allocator = CreateAllocator(20, Strategy(bestFit));
        var first = Assert.IsType<AllocationRecord>(allocator.Allocate(7));
        Assert.NotNull(allocator.Allocate(2));
        var third = Assert.IsType<AllocationRecord>(allocator.Allocate(4));
        Assert.NotNull(allocator.Allocate(2));
        Assert.True(allocator.Free(first.Id));
        Assert.True(allocator.Free(third.Id));

        var result = Assert.IsType<AllocationRecord>(allocator.Allocate(3));

        Assert.Equal(expectedStart, result.Start);
        Assert.Equal(5UL, result.Id);
        AssertPartition(allocator, 20);
    }

    [Fact]
    public void FragmentationCanPreventAllocationWithoutChangingStateOrConsumingAnId()
    {
        IHeapAllocator allocator = CreateAllocator();
        var first = Assert.IsType<AllocationRecord>(allocator.Allocate(4));
        Assert.NotNull(allocator.Allocate(4));
        var third = Assert.IsType<AllocationRecord>(allocator.Allocate(4));
        Assert.True(allocator.Free(first.Id));
        Assert.True(allocator.Free(third.Id));
        var blocks = allocator.Blocks;
        var allocations = allocator.Allocations;

        Assert.Null(allocator.Allocate(5));

        Assert.Equal(blocks, allocator.Blocks);
        Assert.Equal(allocations, allocator.Allocations);
        Assert.Equal(4UL, Assert.IsType<AllocationRecord>(allocator.Allocate(4)).Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidSizesAreRejectedBeforeCallingTheStrategy(int size)
    {
        var strategy = new CallbackStrategy { Select = (_, _) => throw new Exception("Unexpected strategy call.") };
        IHeapAllocator allocator = CreateAllocator(strategy: strategy);

        Assert.Throws<ArgumentOutOfRangeException>(() => allocator.Allocate(size));
        Assert.Equal(new MemoryBlock(3, 12), Assert.Single(allocator.Blocks));
        Assert.Empty(allocator.Allocations);

        strategy.Select = new FirstFitStrategy().FindBlock;
        Assert.Equal(1UL, Assert.IsType<AllocationRecord>(allocator.Allocate(1)).Id);
    }

    [Theory]
    [InlineData(true, false, 3UL, 8)]
    [InlineData(false, true, 7UL, 8)]
    [InlineData(true, true, 3UL, 12)]
    public void FreeCoalescesWithEachAvailableNeighbor(bool left, bool right, ulong start, int length)
    {
        IHeapAllocator allocator = CreateAllocator();
        var first = Assert.IsType<AllocationRecord>(allocator.Allocate(4));
        var middle = Assert.IsType<AllocationRecord>(allocator.Allocate(4));
        var last = Assert.IsType<AllocationRecord>(allocator.Allocate(4));
        if (left)
        {
            Assert.True(allocator.Free(first.Id));
        }
        if (right)
        {
            Assert.True(allocator.Free(last.Id));
        }

        Assert.True(allocator.Free(middle.Id));

        Assert.DoesNotContain(allocator.Allocations, allocation => allocation.Id == middle.Id);
        Assert.Equal(new MemoryBlock(start, length), Assert.Single(allocator.Blocks, block => block.IsFree));
        AssertPartition(allocator, 12);
    }

    [Fact]
    public void FreeReturnsFalseForZeroUnknownAndAlreadyReleasedIds()
    {
        IHeapAllocator allocator = CreateAllocator();
        var first = Assert.IsType<AllocationRecord>(allocator.Allocate(4));
        var second = Assert.IsType<AllocationRecord>(allocator.Allocate(3));
        Assert.True(allocator.Free(first.Id));
        var blocks = allocator.Blocks;
        var allocations = allocator.Allocations;

        Assert.False(allocator.Free(0));
        Assert.False(allocator.Free(ulong.MaxValue));
        Assert.False(allocator.Free(first.Id));
        Assert.Equal(blocks, allocator.Blocks);
        Assert.Equal(allocations, allocator.Allocations);

        Assert.True(allocator.Free(second.Id));
        Assert.Equal(new MemoryBlock(3, 12), Assert.Single(allocator.Blocks));
        Assert.Empty(allocator.Allocations);
        Assert.Equal(3UL, Assert.IsType<AllocationRecord>(allocator.Allocate(1)).Id);
    }

    [Fact]
    public void ResetClearsMetadataWithoutReusingIdentitiesOrChangingPhysicalBytes()
    {
        var memory = new PhysicalMemory(16);
        memory.WriteBytes(3, [0xAB, 0xCD, 0xEF]);
        byte[] originalBytes = memory.ReadBytes(0, memory.Capacity);
        IHeapAllocator allocator = CreateAllocator();
        var first = Assert.IsType<AllocationRecord>(allocator.Allocate(2));
        Assert.Equal(originalBytes, memory.ReadBytes(0, memory.Capacity));
        Assert.True(allocator.Free(first.Id));
        Assert.Equal(originalBytes, memory.ReadBytes(0, memory.Capacity));
        var second = Assert.IsType<AllocationRecord>(allocator.Allocate(4));

        allocator.Reset();

        Assert.Equal(new MemoryBlock(3, 12), Assert.Single(allocator.Blocks));
        Assert.Empty(allocator.Allocations);
        Assert.False(allocator.Free(second.Id));
        Assert.Equal(originalBytes, memory.ReadBytes(0, memory.Capacity));
        Assert.Equal(second.Id + 1, Assert.IsType<AllocationRecord>(allocator.Allocate(1)).Id);
    }

    [Fact]
    public void SnapshotsAreReadOnlyAndStayIndependentAcrossSubsequentOperations()
    {
        IHeapAllocator allocator = CreateAllocator();
        var initial = allocator.Blocks;
        var active = Assert.IsType<AllocationRecord>(allocator.Allocate(4));
        var blocks = allocator.Blocks;
        var allocations = allocator.Allocations;

        var blockList = Assert.IsAssignableFrom<IList<MemoryBlock>>(blocks);
        var allocationList = Assert.IsAssignableFrom<IList<AllocationRecord>>(allocations);
        Assert.Throws<NotSupportedException>(() => blockList[0] = new MemoryBlock(3, 12));
        Assert.Throws<NotSupportedException>(() => allocationList.Clear());
        Assert.Equal(allocations, allocator.Allocations);

        Assert.True(allocator.Free(active.Id));
        Assert.NotNull(allocator.Allocate(2));
        allocator.Reset();

        Assert.Equal(new MemoryBlock(3, 12), Assert.Single(initial));
        Assert.Equal(new MemoryBlock[] { new(3, 4, active.Id), new(7, 8) }, blocks);
        Assert.Same(active, Assert.Single(allocations));
        Assert.Empty(allocator.Allocations);
    }

    [Fact]
    public void ConstructorRejectsNullDependencies()
    {
        Assert.Throws<ArgumentNullException>(() => new HeapAllocator(null!, new FirstFitStrategy()));
        Assert.Throws<ArgumentNullException>(() => new HeapAllocator(new MemoryLayout(), null!));
    }

    [Theory]
    [InlineData("equal copy", 2)]
    [InlineData("foreign block", 2)]
    [InlineData("occupied block", 2)]
    [InlineData("undersized block", 5)]
    public void RejectsInvalidSelectionsWithoutChangingStateOrConsumingAnId(string result, int size)
    {
        var strategy = new CallbackStrategy();
        IHeapAllocator allocator = CreateAllocator(strategy: strategy);
        Assert.NotNull(allocator.Allocate(8));
        var blocks = allocator.Blocks;
        var allocations = allocator.Allocations;
        strategy.Select = (candidates, _) => result switch
        {
            "equal copy" => candidates[1] with { },
            "foreign block" => new MemoryBlock(0, 12),
            "occupied block" => candidates[0],
            "undersized block" => candidates[1],
            _ => throw new ArgumentException("Unknown test case.", nameof(result))
        };

        Assert.Throws<InvalidOperationException>(() => allocator.Allocate(size));
        Assert.Equal(blocks, allocator.Blocks);
        Assert.Equal(allocations, allocator.Allocations);

        strategy.Select = new FirstFitStrategy().FindBlock;
        Assert.Equal(2UL, Assert.IsType<AllocationRecord>(allocator.Allocate(2)).Id);
    }

    [Fact]
    public void StrategyReceivesAnImmutableSnapshot()
    {
        var strategy = new CallbackStrategy();
        IReadOnlyList<MemoryBlock>? supplied = null;
        strategy.Select = (blocks, _) =>
        {
            supplied = blocks;
            var list = Assert.IsAssignableFrom<IList<MemoryBlock>>(blocks);
            Assert.Throws<NotSupportedException>(() => list.Clear());
            return blocks[0];
        };
        IHeapAllocator allocator = CreateAllocator(strategy: strategy);

        Assert.NotNull(allocator.Allocate(4));

        Assert.Equal(new MemoryBlock(3, 12), Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<MemoryBlock>>(supplied)));
        AssertPartition(allocator, 12);
    }

    [Fact]
    public void ExhaustedIdentitiesNeverWrapAndRemainExhaustedAfterReset()
    {
        var allocator = CreateAllocator();
        // Reach the boundary without exposing a production-only testing hook.
        var counter = typeof(HeapAllocator).GetField("_lastAllocationId", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(counter);
        counter.SetValue(allocator, ulong.MaxValue - 1);
        var last = Assert.IsType<AllocationRecord>(allocator.Allocate(4));
        Assert.Equal(ulong.MaxValue, last.Id);
        var blocks = allocator.Blocks;
        var allocations = allocator.Allocations;

        Assert.Throws<InvalidOperationException>(() => allocator.Allocate(1));
        Assert.Equal(blocks, allocator.Blocks);
        Assert.Equal(allocations, allocator.Allocations);

        allocator.Reset();

        Assert.Throws<InvalidOperationException>(() => allocator.Allocate(1));
        Assert.Equal(new MemoryBlock(3, 12), Assert.Single(allocator.Blocks));
        Assert.Empty(allocator.Allocations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InterleavedOperationsPreservePartitionAndAllocationCorrespondence(bool bestFit)
    {
        IHeapAllocator allocator = CreateAllocator(24, Strategy(bestFit));
        var random = new Random(5005);
        ulong lastId = 0;
        for (int step = 0; step < 100; step++)
        {
            var active = allocator.Allocations;
            if (step % 23 == 22)
            {
                allocator.Reset();
            }
            else if (active.Count > 0 && step % 3 == 2)
            {
                Assert.True(allocator.Free(active[random.Next(active.Count)].Id));
            }
            else if (allocator.Allocate(random.Next(1, 9)) is { } allocation)
            {
                Assert.Equal(++lastId, allocation.Id);
            }

            AssertPartition(allocator, 24);
        }
    }

    private static void AssertPartition(IHeapAllocator allocator, int heapLength)
    {
        var allocations = allocator.Allocations.ToDictionary(allocation => allocation.Id);
        ulong nextStart = 3;
        bool previousWasFree = false;
        foreach (MemoryBlock block in allocator.Blocks)
        {
            Assert.Equal(nextStart, block.Start);
            Assert.True(block.Length > 0);
            Assert.False(previousWasFree && block.IsFree);
            if (block.AllocationId is ulong id)
            {
                Assert.True(id > 0);
                Assert.True(allocations.Remove(id, out AllocationRecord? allocation));
                Assert.Equal(new AllocationRecord(id, block.Start, block.Length, block.Length, MemoryRegionType.Heap), allocation);
            }

            previousWasFree = block.IsFree;
            nextStart = block.End;
        }

        Assert.Equal(3UL + (ulong)heapLength, nextStart);
        Assert.Empty(allocations);
    }

    private static HeapAllocator CreateAllocator(int heapLength = 12, IAllocationStrategy? strategy = null)
    {
        var layout = new MemoryLayout(heapLength + 4, [
            new(MemoryRegionType.Reserved, 0, 1),
            new(MemoryRegionType.Static, 1, 2),
            new(MemoryRegionType.Heap, 3, heapLength),
            new(MemoryRegionType.Stack, 3UL + (ulong)heapLength, 1)
        ]);
        return new HeapAllocator(layout, strategy ?? new FirstFitStrategy());
    }

    private static IAllocationStrategy Strategy(bool bestFit) =>
        bestFit ? new BestFitStrategy() : new FirstFitStrategy();

    private sealed class CallbackStrategy : IAllocationStrategy
    {
        public Func<IReadOnlyList<MemoryBlock>, int, MemoryBlock?> Select { get; set; } =
            new FirstFitStrategy().FindBlock;

        public MemoryBlock? FindBlock(IReadOnlyList<MemoryBlock> blocks, int requestedSize) =>
            Select(blocks, requestedSize);
    }
}
