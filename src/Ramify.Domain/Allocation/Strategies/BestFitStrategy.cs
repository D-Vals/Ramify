#nullable enable

namespace Ramify.Domain.Allocation.Strategies;

public sealed class BestFitStrategy : IAllocationStrategy
{
    public MemoryBlock? FindBlock(IReadOnlyList<MemoryBlock> blocks, int requestedSize)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedSize);

        MemoryBlock? best = null;
        foreach (MemoryBlock block in blocks)
        {
            // Retain the first candidate of each size because addresses are already sorted.
            if (block.IsFree && block.Length >= requestedSize &&
                (best is null || block.Length < best.Length))
            {
                best = block;
            }
        }

        return best;
    }
}
