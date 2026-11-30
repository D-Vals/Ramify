#nullable enable

using Ramify.Domain.Allocation.Strategies;
using Ramify.Domain.Memory;

namespace Ramify.Domain.Allocation;

public sealed class HeapAllocator : IHeapAllocator
{
    private readonly MemoryBlock _initialBlock;
    private readonly IAllocationStrategy _strategy;
    private readonly List<MemoryBlock> _blocks;
    private readonly Dictionary<ulong, AllocationRecord> _allocations = [];
    private ulong _lastAllocationId;

    public HeapAllocator(IMemoryLayout layout, IAllocationStrategy strategy)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(strategy);

        MemoryRegion heap = layout.GetRegion(MemoryRegionType.Heap);
        _initialBlock = new MemoryBlock(heap.Start, heap.Length);
        _blocks = [_initialBlock];
        _strategy = strategy;
    }

    public IReadOnlyList<MemoryBlock> Blocks => Array.AsReadOnly(_blocks.ToArray());

    public IReadOnlyList<AllocationRecord> Allocations => Array.AsReadOnly(_allocations.Values.ToArray());

    public AllocationRecord? Allocate(int requestedSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedSize);

        IReadOnlyList<MemoryBlock> candidates = Blocks;
        MemoryBlock? selected = _strategy.FindBlock(candidates, requestedSize);
        if (selected is null)
        {
            return null;
        }

        int index = GetSelectedIndex(candidates, selected, requestedSize);
        if (_lastAllocationId == ulong.MaxValue)
        {
            throw new InvalidOperationException("Allocation identity space is exhausted.");
        }

        ulong id = _lastAllocationId + 1;
        var allocation = new AllocationRecord(id, selected.Start, requestedSize, requestedSize, MemoryRegionType.Heap);
        OccupyBlock(index, selected, allocation);
        _lastAllocationId = id;
        return allocation;
    }

    public bool Free(ulong allocationId)
    {
        if (!_allocations.ContainsKey(allocationId))
        {
            return false;
        }

        int index = _blocks.FindIndex(block => block.AllocationId == allocationId);
        CoalesceReleasedBlock(index);
        _allocations.Remove(allocationId);
        return true;
    }

    public void Reset()
    {
        _blocks.Clear();
        _blocks.Add(_initialBlock);
        _allocations.Clear();
    }

    private int GetSelectedIndex(IReadOnlyList<MemoryBlock> candidates, MemoryBlock selected, int requestedSize)
    {
        int index = _blocks.FindIndex(block => ReferenceEquals(block, selected));
        if (index < 0 || !candidates.Any(block => ReferenceEquals(block, selected)) ||
            !selected.IsFree || selected.Length < requestedSize)
        {
            throw new InvalidOperationException("The strategy must select a sufficiently large free block from its input.");
        }

        return index;
    }

    private void OccupyBlock(int index, MemoryBlock selected, AllocationRecord allocation)
    {
        var occupied = new MemoryBlock(selected.Start, allocation.AllocatedSize, allocation.Id);
        int remaining = selected.Length - occupied.Length;
        if (remaining > 0)
        {
            _blocks.Insert(index + 1, new MemoryBlock(occupied.End, remaining));
        }

        _blocks[index] = occupied;
        _allocations.Add(allocation.Id, allocation);
    }

    private void CoalesceReleasedBlock(int index)
    {
        int first = index > 0 && _blocks[index - 1].IsFree ? index - 1 : index;
        int last = index + 1 < _blocks.Count && _blocks[index + 1].IsFree ? index + 1 : index;
        ulong start = _blocks[first].Start;
        int length = (int)(_blocks[last].End - start);

        _blocks[first] = new MemoryBlock(start, length);
        _blocks.RemoveRange(first + 1, last - first);
    }
}
