#nullable enable

using System.Globalization;
using Ramify.Application.Interfaces;
using Ramify.Application.Models.Execution;
using Ramify.Application.Models.Simulation;
using Ramify.Domain.Allocation;
using Ramify.Domain.Memory;

namespace Ramify.Application.Services;

public sealed partial class MemorySimulationService : ISimulationExecutionService
{
    private readonly object _sync = new();
    private readonly IPhysicalMemory _memory;
    private readonly IHeapAllocator _heap;
    private readonly TypedMemory _typed;
    private readonly SwitchableAllocationStrategy _strategy = new();
    private readonly IReadOnlyList<MemoryRegionSnapshot> _regions;
    private readonly int _heapCapacity;

    public MemorySimulationService() : this(4096)
    {
    }

    public MemorySimulationService(int capacity)
    {
        ValidateCapacity(capacity);
        int unit = capacity / 16;
        var layout = new MemoryLayout(capacity, [
            new(MemoryRegionType.Reserved, 0, unit),
            new(MemoryRegionType.Static, (ulong)unit, 3 * unit),
            new(MemoryRegionType.Heap, (ulong)(4 * unit), 8 * unit),
            new(MemoryRegionType.Stack, (ulong)(12 * unit), 4 * unit)
        ]);
        _memory = new PhysicalMemory(layout.Capacity);
        _heap = new HeapAllocator(layout, _strategy);
        _typed = new TypedMemory(_memory, layout, _heap);
        _heapCapacity = layout.GetRegion(MemoryRegionType.Heap).Length;
        _regions = Array.AsReadOnly(layout.Regions.Select(region =>
            new MemoryRegionSnapshot(region.Type.ToString(), region.Start, region.Length)).ToArray());
    }

    internal static void ValidateCapacity(int capacity)
    {
        if (capacity is not (64 or 256 or 1024 or 4096))
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Unsupported simulation capacity.");
        }
    }

    public SimulationSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            return CaptureSnapshot();
        }
    }

    public SimulationOperationResult Allocate(int requestedSize)
    {
        lock (_sync)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedSize);
            if (ExecutionActive) return Busy();
            bool success = _typed.AllocateManual(requestedSize) is not null;
            return new SimulationOperationResult(success, success ? null : "INSUFFICIENT_MEMORY", CaptureSnapshot());
        }
    }

    public SimulationOperationResult Free(ulong allocationId)
    {
        lock (_sync)
        {
            if (ExecutionActive) return Busy();
            bool success = _typed.FreeManual(allocationId);
            return new SimulationOperationResult(success, success ? null : "ALLOCATION_NOT_FOUND", CaptureSnapshot());
        }
    }

    public SimulationSnapshot SetStrategy(AllocationStrategyType strategy)
    {
        lock (_sync)
        {
            RejectActiveExecution();
            _strategy.Select(strategy);
            return CaptureSnapshot();
        }
    }

    public SimulationSnapshot Reset()
    {
        lock (_sync)
        {
            _typed.Reset();
            _interpreter = null;
            _executionId = null;
            return CaptureSnapshot();
        }
    }

    private SimulationOperationResult Busy() =>
        new(false, SimulationExecutionConflictException.ExecutionActive, CaptureSnapshot());

    private SimulationSnapshot CaptureSnapshot()
    {
        AllocationSnapshot[] allocations = _heap.Allocations.Select(allocation => new AllocationSnapshot(
            FormatId(allocation.Id), allocation.Start, allocation.RequestedSize, allocation.AllocatedSize)).ToArray();
        IReadOnlyList<MemoryBlock> blocks = _heap.Blocks;
        var blockSnapshots = new MemoryBlockSnapshot[blocks.Count];
        int freeBytes = 0;
        int largestFreeBlock = 0;
        for (int index = 0; index < blocks.Count; index++)
        {
            MemoryBlock block = blocks[index];
            string? id = block.AllocationId is ulong allocationId ? FormatId(allocationId) : null;
            blockSnapshots[index] = new MemoryBlockSnapshot(block.Start, block.Length, id);
            if (block.IsFree)
            {
                freeBytes += block.Length;
                largestFreeBlock = Math.Max(largestFreeBlock, block.Length);
            }
        }

        var statistics = new HeapStatistics(_heapCapacity, _heapCapacity - freeBytes, freeBytes, largestFreeBlock, allocations.Length);
        return new SimulationSnapshot(_memory.Capacity, _memory.ReadBytes(0, _memory.Capacity), _regions,
            Array.AsReadOnly(blockSnapshots), Array.AsReadOnly(allocations), _strategy.Selected, statistics);
    }

    private static string FormatId(ulong id) => id.ToString(CultureInfo.InvariantCulture);
}
