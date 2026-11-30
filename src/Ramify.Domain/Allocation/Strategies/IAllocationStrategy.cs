#nullable enable
namespace Ramify.Domain.Allocation.Strategies;

public interface IAllocationStrategy
{
    MemoryBlock? FindBlock(
        IReadOnlyList<MemoryBlock> blocks,
        int requestedSize);
}