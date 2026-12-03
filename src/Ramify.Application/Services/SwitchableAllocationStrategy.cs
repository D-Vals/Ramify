#nullable enable

using Ramify.Application.Models.Simulation;
using Ramify.Domain.Allocation;
using Ramify.Domain.Allocation.Strategies;

namespace Ramify.Application.Services;

internal sealed class SwitchableAllocationStrategy : IAllocationStrategy
{
    private readonly FirstFitStrategy _firstFit = new();
    private readonly BestFitStrategy _bestFit = new();
    private IAllocationStrategy _current;

    public SwitchableAllocationStrategy()
    {
        _current = _firstFit;
    }

    public AllocationStrategyType Selected { get; private set; } = AllocationStrategyType.FirstFit;

    public void Select(AllocationStrategyType strategy)
    {
        _current = strategy switch
        {
            AllocationStrategyType.FirstFit => _firstFit,
            AllocationStrategyType.BestFit => _bestFit,
            _ => throw new ArgumentOutOfRangeException(nameof(strategy), strategy, "Undefined allocation strategy.")
        };
        Selected = strategy;
    }

    public MemoryBlock? FindBlock(IReadOnlyList<MemoryBlock> blocks, int requestedSize) =>
        _current.FindBlock(blocks, requestedSize);
}
