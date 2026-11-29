#nullable enable

using Ramify.Domain.Memory;

namespace Ramify.Domain.Tests.Memory;

public class MemoryLayoutTests
{
    [Fact]
    public void DefaultLayoutMatchesSpecification()
    {
        IMemoryLayout layout = new MemoryLayout();
        MemoryRegion[] expected =
        [
            new(MemoryRegionType.Reserved, 0, 256),
            new(MemoryRegionType.Static, 256, 768),
            new(MemoryRegionType.Heap, 1024, 2048),
            new(MemoryRegionType.Stack, 3072, 1024)
        ];

        Assert.Equal(4096, layout.Capacity);
        Assert.Equal(expected, layout.Regions);
        foreach (MemoryRegion region in expected)
        {
            Assert.Equal(region, layout.GetRegion(region.Type));
        }
    }

    [Fact]
    public void EveryPhysicalAddressResolvesToItsOnlyContainingRegion()
    {
        foreach (IMemoryLayout layout in new[] { new MemoryLayout(), new MemoryLayout(10, CustomRegions()) })
        {
            for (ulong address = 0; address < (ulong)layout.Capacity; address++)
            {
                MemoryRegion expected = Assert.Single(layout.Regions, region => region.Contains(address));
                Assert.Same(expected, layout.ResolveAddress(address));
            }
        }
    }

    [Fact]
    public void CustomLayoutKeepsTheConfiguredCapacityAndRegions()
    {
        MemoryRegion[] regions = CustomRegions();
        IMemoryLayout layout = new MemoryLayout(10, regions);

        Assert.Equal(10, layout.Capacity);
        Assert.Equal(regions, layout.Regions);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonpositiveCapacityIsRejected(int capacity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemoryLayout(capacity, CustomRegions()));
    }

    [Fact]
    public void NullCollectionIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => new MemoryLayout(10, null!));
    }

    [Theory]
    [InlineData(0, 1, 2)] // Leading gap.
    [InlineData(1, 1, 3)] // Overlap.
    [InlineData(1, 3, 1)] // Interior gap.
    [InlineData(3, 7, 2)] // Trailing gap.
    [InlineData(3, 7, 4)] // Beyond capacity.
    [InlineData(3, ulong.MaxValue - 3, 3)] // Representable end beyond capacity.
    public void RegionsMustPartitionPhysicalMemory(int index, ulong start, int length)
    {
        MemoryRegion[] regions = CustomRegions();
        regions[index] = new MemoryRegion(regions[index].Type, start, length);

        Assert.Throws<ArgumentException>(() => new MemoryLayout(10, regions));
    }

    [Fact]
    public void EachRegionTypeMustAppearExactlyOnceAndInOrder()
    {
        MemoryRegion[] regions = CustomRegions();
        Assert.Throws<ArgumentException>(() => new MemoryLayout(10, regions[..3]));
        Assert.Throws<ArgumentException>(() => new MemoryLayout(10, [.. regions, regions[3]]));

        regions[1] = new MemoryRegion(MemoryRegionType.Reserved, 2, 2);
        Assert.Throws<ArgumentException>(() => new MemoryLayout(10, regions));

        regions[0] = new MemoryRegion(MemoryRegionType.Static, 0, 2);
        Assert.Throws<ArgumentException>(() => new MemoryLayout(10, regions));
    }

    [Theory]
    [InlineData(4096UL)]
    [InlineData(4097UL)]
    [InlineData(ulong.MaxValue)]
    public void InvalidPhysicalAddressesAreRejected(ulong address)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemoryLayout().ResolveAddress(address));
    }

    [Fact]
    public void UndefinedRegionTypeIsRejectedOnLookup()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemoryLayout().GetRegion((MemoryRegionType)4));
    }

    [Fact]
    public void LayoutTakesAnImmutableSnapshotOfTheSuppliedCollection()
    {
        MemoryRegion[] regions = CustomRegions();
        MemoryRegion first = regions[0];
        IMemoryLayout layout = new MemoryLayout(10, regions);

        regions[0] = regions[1];
        var exposed = Assert.IsAssignableFrom<IList<MemoryRegion>>(layout.Regions);
        Assert.Throws<NotSupportedException>(() => exposed[0] = regions[1]);

        Assert.Same(first, layout.Regions[0]);
        Assert.Same(first, layout.ResolveAddress(0));
    }

    private static MemoryRegion[] CustomRegions() =>
    [
        new(MemoryRegionType.Reserved, 0, 2),
        new(MemoryRegionType.Static, 2, 2),
        new(MemoryRegionType.Heap, 4, 3),
        new(MemoryRegionType.Stack, 7, 3)
    ];
}
