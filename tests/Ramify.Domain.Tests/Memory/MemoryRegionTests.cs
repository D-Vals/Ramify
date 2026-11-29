#nullable enable

using Ramify.Domain.Memory;

namespace Ramify.Domain.Tests.Memory;

public class MemoryRegionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonpositiveRegionLengthIsRejected(int length)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemoryRegion(MemoryRegionType.Heap, 0, length));
    }

    [Fact]
    public void UndefinedTypeAndOverflowingEndAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemoryRegion((MemoryRegionType)4, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemoryRegion(MemoryRegionType.Heap, ulong.MaxValue, 1));
    }

    [Fact]
    public void HighestRepresentableExclusiveEndIsValid()
    {
        var region = new MemoryRegion(MemoryRegionType.Heap, ulong.MaxValue - 1, 1);

        Assert.Equal(ulong.MaxValue, region.End);
        Assert.True(region.Contains(ulong.MaxValue - 1, 1));
        Assert.False(region.Contains(ulong.MaxValue - 1, 2));
        Assert.True(region.Contains(ulong.MaxValue, 0));
    }

    [Theory]
    [InlineData(9UL, false)]
    [InlineData(10UL, true)]
    [InlineData(13UL, true)]
    [InlineData(14UL, false)]
    public void AddressContainmentUsesAHalfOpenInterval(ulong address, bool expected)
    {
        var region = new MemoryRegion(MemoryRegionType.Heap, 10, 4);
        Assert.Equal(expected, region.Contains(address));
    }

    [Theory]
    [InlineData(9UL, 1, false)]
    [InlineData(9UL, 0, false)]
    [InlineData(10UL, 0, true)]
    [InlineData(10UL, 4, true)]
    [InlineData(11UL, 0, true)]
    [InlineData(11UL, 2, true)]
    [InlineData(13UL, 2, false)]
    [InlineData(14UL, 0, true)]
    [InlineData(14UL, 1, false)]
    [InlineData(15UL, 0, false)]
    [InlineData(ulong.MaxValue, 2, false)]
    public void RangeContainmentChecksBothBoundaries(ulong address, int length, bool expected)
    {
        var region = new MemoryRegion(MemoryRegionType.Heap, 10, 4);
        Assert.Equal(expected, region.Contains(address, length));
    }

    [Fact]
    public void NegativeRangeLengthIsRejectedEvenOutsideTheRegion()
    {
        var region = new MemoryRegion(MemoryRegionType.Heap, 10, 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => region.Contains(0, -1));
    }
}
