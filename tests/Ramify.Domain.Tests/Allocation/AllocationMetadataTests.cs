#nullable enable

using Ramify.Domain.Allocation;
using Ramify.Domain.Memory;

namespace Ramify.Domain.Tests.Allocation;

public class AllocationMetadataTests
{
    [Fact]
    public void BlockWithoutAllocationIdIsFree()
    {
        var block = new MemoryBlock(12, 4);

        Assert.Equal(12UL, block.Start);
        Assert.Equal(4, block.Length);
        Assert.Equal(16UL, block.End);
        Assert.Null(block.AllocationId);
        Assert.True(block.IsFree);
    }

    [Fact]
    public void OccupiedBlockPreservesItsAllocationIdAtTheHighestValidEnd()
    {
        var block = new MemoryBlock(ulong.MaxValue - 4, 4, ulong.MaxValue);

        Assert.Equal(ulong.MaxValue, block.End);
        Assert.Equal(ulong.MaxValue, block.AllocationId);
        Assert.False(block.IsFree);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void BlockRejectsNonpositiveLength(int length)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemoryBlock(0, length));
    }

    [Fact]
    public void BlockRejectsAnEndThatWouldOverflow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemoryBlock(ulong.MaxValue - 4, 5));
    }

    [Fact]
    public void BothRecordsRejectZeroAllocationId()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemoryBlock(0, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AllocationRecord(0, 0, 1, 1, MemoryRegionType.Heap));
    }

    [Theory]
    [InlineData(MemoryRegionType.Static, 4, 4)]
    [InlineData(MemoryRegionType.Heap, 3, 4)]
    [InlineData(MemoryRegionType.Stack, 3, 4)]
    public void AllocationPreservesItsMetadataAtTheHighestValidEnd(MemoryRegionType region, int requested, int allocated)
    {
        ulong start = ulong.MaxValue - (ulong)allocated;
        var record = new AllocationRecord(ulong.MaxValue, start, requested, allocated, region);

        Assert.Equal(ulong.MaxValue, record.Id);
        Assert.Equal(start, record.Start);
        Assert.Equal(requested, record.RequestedSize);
        Assert.Equal(allocated, record.AllocatedSize);
        Assert.Equal(region, record.Region);
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(-1, 4)]
    [InlineData(1, 0)]
    [InlineData(1, -1)]
    [InlineData(5, 4)]
    public void AllocationRejectsInvalidSizes(int requested, int allocated)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AllocationRecord(1, 0, requested, allocated, MemoryRegionType.Heap));
    }

    [Fact]
    public void AllocationRejectsAnOverflowingAllocatedExtentEvenWhenTheRequestedExtentFits()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AllocationRecord(1, ulong.MaxValue - 4, 4, 5, MemoryRegionType.Heap));
    }

    [Theory]
    [InlineData(MemoryRegionType.Reserved)]
    [InlineData((MemoryRegionType)(-1))]
    [InlineData((MemoryRegionType)4)]
    public void AllocationRejectsInvalidRegions(MemoryRegionType region)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AllocationRecord(1, 0, 1, 1, region));
    }

    [Theory]
    [InlineData(typeof(MemoryBlock))]
    [InlineData(typeof(AllocationRecord))]
    public void MetadataIsSealedAndExposesNoPropertySetters(Type metadataType)
    {
        Assert.True(metadataType.IsSealed);
        Assert.All(metadataType.GetProperties(), property => Assert.False(property.CanWrite));
    }

    [Fact]
    public void BlockEqualityUsesAllStoredValues()
    {
        var block = new MemoryBlock(10, 4, 7);
        var equal = new MemoryBlock(10, 4, 7);

        Assert.Equal(new MemoryBlock(10, 4), new MemoryBlock(10, 4, null));
        Assert.Equal(block, equal);
        Assert.Equal(block.GetHashCode(), equal.GetHashCode());
        Assert.NotEqual(block, new MemoryBlock(11, 4, 7));
        Assert.NotEqual(block, new MemoryBlock(10, 5, 7));
        Assert.NotEqual(block, new MemoryBlock(10, 4, 8));
        Assert.NotEqual(block, new MemoryBlock(10, 4));
    }

    [Fact]
    public void AllocationEqualityUsesAllStoredValues()
    {
        var record = new AllocationRecord(7, 10, 3, 4, MemoryRegionType.Heap);
        var equal = new AllocationRecord(7, 10, 3, 4, MemoryRegionType.Heap);

        Assert.Equal(record, equal);
        Assert.Equal(record.GetHashCode(), equal.GetHashCode());
        Assert.NotEqual(record, new AllocationRecord(8, 10, 3, 4, MemoryRegionType.Heap));
        Assert.NotEqual(record, new AllocationRecord(7, 11, 3, 4, MemoryRegionType.Heap));
        Assert.NotEqual(record, new AllocationRecord(7, 10, 2, 4, MemoryRegionType.Heap));
        Assert.NotEqual(record, new AllocationRecord(7, 10, 3, 5, MemoryRegionType.Heap));
        Assert.NotEqual(record, new AllocationRecord(7, 10, 3, 4, MemoryRegionType.Stack));
    }
}
