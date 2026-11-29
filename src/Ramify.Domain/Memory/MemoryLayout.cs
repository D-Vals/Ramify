#nullable enable

namespace Ramify.Domain.Memory;

public sealed class MemoryLayout : IMemoryLayout
{
    private const int RegionCount = 4;

    public MemoryLayout()
        : this(4096, [
            new(MemoryRegionType.Reserved, 0, 256),
            new(MemoryRegionType.Static, 256, 768),
            new(MemoryRegionType.Heap, 1024, 2048),
            new(MemoryRegionType.Stack, 3072, 1024)
        ])
    {
    }

    public MemoryLayout(int capacity, IEnumerable<MemoryRegion> regions)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        ArgumentNullException.ThrowIfNull(regions);

        MemoryRegion[] snapshot = regions.Take(RegionCount + 1).ToArray();
        ValidateRegions(snapshot, (ulong)capacity);
        Capacity = capacity;
        Regions = Array.AsReadOnly(snapshot);
    }

    public int Capacity { get; }

    public IReadOnlyList<MemoryRegion> Regions { get; }

    public MemoryRegion GetRegion(MemoryRegionType type)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Undefined memory region type.");
        }

        return Regions[(int)type];
    }

    public MemoryRegion ResolveAddress(ulong address)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(address, (ulong)Capacity);
        return Regions.First(region => region.Contains(address));
    }

    private static void ValidateRegions(MemoryRegion[] regions, ulong capacity)
    {
        if (regions.Length != RegionCount)
        {
            throw new ArgumentException("Exactly four regions are required.", nameof(regions));
        }

        ulong nextStart = 0;
        for (int index = 0; index < regions.Length; index++)
        {
            MemoryRegion region = regions[index];
            if (region is null || region.Type != (MemoryRegionType)index)
            {
                throw new ArgumentException("Regions must appear once each in Reserved, Static, Heap, Stack order.", nameof(regions));
            }

            if (region.Start != nextStart || region.End > capacity)
            {
                throw new ArgumentException("Regions must be contiguous and within physical memory.", nameof(regions));
            }

            nextStart = region.End;
        }

        if (nextStart != capacity)
        {
            throw new ArgumentException("Regions must cover all physical memory.", nameof(regions));
        }
    }
}
