#nullable enable

namespace Ramify.Domain.Allocation.Strategies;

public sealed class FirstFitStrategy : IAllocationStrategy
{
    public MemoryBlock? FindBlock(IReadOnlyList<MemoryBlock> blocks, int requestedSize)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedSize);

        foreach (MemoryBlock block in blocks)
        {
            if (block.IsFree && block.Length >= requestedSize)
            {
                return block;
            }
        }

        return null;
    }
}
