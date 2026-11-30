#nullable enable

using Ramify.Domain.Allocation;
using Ramify.Domain.Allocation.Strategies;

namespace Ramify.Domain.Tests.Allocation;

public class AllocationStrategyTests
{
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void StrategiesSelectOriginalFirstFitOrSmallestFitThroughTheSameContract(bool bestFit, int expectedIndex)
    {
        IAllocationStrategy strategy = CreateStrategy(bestFit);
        var blocks = new List<MemoryBlock> { new(0, 2), new(2, 8), new(10, 4), new(14, 6) };
        MemoryBlock[] original = blocks.ToArray();

        Assert.Same(original[expectedIndex], strategy.FindBlock(blocks, 3));

        Assert.Equal(original, blocks);
        for (int index = 0; index < original.Length; index++)
        {
            Assert.Same(original[index], blocks[index]);
        }
    }

    [Fact]
    public void BestFitKeepsTheLowestAddressAmongEqualSmallestCandidates()
    {
        IAllocationStrategy strategy = new BestFitStrategy();
        MemoryBlock[] blocks = [new(0, 8), new(8, 4), new(12, 2, 1), new(14, 4)];

        Assert.Same(blocks[1], strategy.FindBlock(blocks, 3));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StrategiesSkipOccupiedBlocksAndAcceptAnExactFit(bool bestFit)
    {
        IAllocationStrategy strategy = CreateStrategy(bestFit);
        MemoryBlock[] blocks = [new(0, 4, 1), new(4, 9, 2), new(13, 4), new(17, 8)];

        Assert.Same(blocks[2], strategy.FindBlock(blocks, 4));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StrategiesReturnNullWhenNoBlockIsSuitable(bool bestFit)
    {
        IAllocationStrategy strategy = CreateStrategy(bestFit);

        Assert.Null(strategy.FindBlock([], 4));
        Assert.Null(strategy.FindBlock([new(0, 4, 1), new(4, 8, 2)], 4));
        Assert.Null(strategy.FindBlock([new(0, 2), new(2, 8, 1), new(10, 3)], 4));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, -1)]
    [InlineData(true, 0)]
    [InlineData(true, -1)]
    public void StrategiesRejectNonpositiveRequestsEvenWithNoBlocks(bool bestFit, int requestedSize)
    {
        IAllocationStrategy strategy = CreateStrategy(bestFit);

        Assert.Throws<ArgumentOutOfRangeException>(() => strategy.FindBlock([], requestedSize));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StrategiesRejectNullCollections(bool bestFit)
    {
        IAllocationStrategy strategy = CreateStrategy(bestFit);

        Assert.Throws<ArgumentNullException>(() => strategy.FindBlock(null!, 1));
    }

    private static IAllocationStrategy CreateStrategy(bool bestFit) =>
        bestFit ? new BestFitStrategy() : new FirstFitStrategy();
}
