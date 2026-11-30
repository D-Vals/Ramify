#nullable enable

using Ramify.Domain.Memory;

namespace Ramify.Domain.Allocation;

public sealed record AllocationRecord
{
    public AllocationRecord(
        ulong id,
        ulong start,
        int requestedSize,
        int allocatedSize,
        MemoryRegionType region)
    {
        if (id == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id), id, "Allocation ID must be positive.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(allocatedSize);

        if (allocatedSize < requestedSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(allocatedSize),
                allocatedSize,
                "Allocated size cannot be less than requested size.");
        }

        if ((ulong)allocatedSize > ulong.MaxValue - start)
        {
            throw new ArgumentOutOfRangeException(
                nameof(allocatedSize),
                allocatedSize,
                "Allocation ending address overflows ulong.");
        }
        
        if (region == MemoryRegionType.Reserved)
        {
            throw new ArgumentOutOfRangeException(
                nameof(region),
                region,
                "Invalid allocation region.");
        }
        if (!Enum.IsDefined(region))
        {
            throw new ArgumentOutOfRangeException(nameof(region), region, "Undefined memory region type.");
        }

        Id = id;
        Start = start;
        RequestedSize = requestedSize;
        AllocatedSize = allocatedSize;
        Region = region;
    }

    public ulong Id { get; }

    public ulong Start { get; }

    public int RequestedSize { get; }

    public int AllocatedSize { get; }

    public MemoryRegionType Region { get; }
}