#nullable enable

using Ramify.Domain.Memory;

namespace Ramify.Domain.Allocation;

public interface IHeapAllocator
{
    IReadOnlyList<MemoryBlock> Blocks { get; }

    IReadOnlyList<AllocationRecord> Allocations { get; }

    AllocationRecord? Allocate(int requestedSize);

    bool Free(ulong allocationId);

    void Reset();
}