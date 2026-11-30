#nullable enable
using Ramify.Domain.Memory;

namespace Ramify.Domain.Allocation;

public sealed record MemoryBlock
{
    public MemoryBlock(ulong start, int length, ulong? allocationId = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);

        ulong blockLength = (ulong)length;
        if (blockLength > ulong.MaxValue - start)
        {
            throw new ArgumentOutOfRangeException(
                nameof(length),
                length,
                "Memory block ending address overflows ulong.");
        }
        if (allocationId == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(allocationId),
                allocationId,
                "Allocation ID must be positive.");
        }

        Start = start;
        Length = length;
        AllocationId = allocationId;
    }
    public ulong Start { get; }
    public int Length { get; }
    public ulong End => Start + (ulong)Length;
    public ulong? AllocationId { get; }
    public bool IsFree => AllocationId is null;
};