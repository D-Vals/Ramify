#nullable enable

using Ramify.Domain.Memory;

namespace Ramify.Domain.Tests.Memory;

public class PhysicalMemoryTests
{
    [Fact]
    public void DefaultMemoryContains4096ZeroBytes()
    {
        IPhysicalMemory memory = new PhysicalMemory();

        Assert.Equal(4096, memory.Capacity);
        Assert.Equal(new byte[4096], memory.ReadBytes(0, 4096));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(17)]
    [InlineData(8192)]
    public void PositiveCapacityDeterminesTheZeroInitializedStorage(int capacity)
    {
        IPhysicalMemory memory = new PhysicalMemory(capacity);

        Assert.Equal(capacity, memory.Capacity);
        Assert.Equal(new byte[capacity], memory.ReadBytes(0, capacity));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonpositiveCapacityIsRejected(int capacity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhysicalMemory(capacity));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    public void IndividualBytesCanBeWrittenAndReadIncludingBothBoundaries(int index)
    {
        IPhysicalMemory memory = new PhysicalMemory(4);
        ulong address = (ulong)index;

        memory.WriteByte(address, 0xA5);

        Assert.Equal((byte)0xA5, memory.ReadByte(address));
    }

    [Fact]
    public void ContiguousWriteChangesOnlyTheRequestedRange()
    {
        IPhysicalMemory memory = new PhysicalMemory(5);
        byte[] data = [10, 20, 30];

        memory.WriteBytes(1, data);

        Assert.Equal(data, memory.ReadBytes(1, 3));
        Assert.Equal(new byte[] { 0, 10, 20, 30, 0 }, memory.ReadBytes(0, 5));
    }

    [Theory]
    [InlineData(4UL)]
    [InlineData(5UL)]
    [InlineData(ulong.MaxValue)]
    public void OutOfBoundsByteAddressesAreRejected(ulong address)
    {
        IPhysicalMemory memory = new PhysicalMemory(4);

        Assert.Throws<ArgumentOutOfRangeException>(() => memory.ReadByte(address));
        Assert.Throws<ArgumentOutOfRangeException>(() => memory.WriteByte(address, 0xFF));
        Assert.Equal(new byte[4], memory.ReadBytes(0, 4));
    }

    [Theory]
    [InlineData(3UL)]
    [InlineData(4UL)]
    [InlineData(5UL)]
    [InlineData(ulong.MaxValue - 1)]
    public void InvalidRangesAreRejectedBeforeAnyBytesChange(ulong address)
    {
        IPhysicalMemory memory = new PhysicalMemory(4);
        byte[] original = [1, 2, 3, 4];
        memory.WriteBytes(0, original);

        Assert.Throws<ArgumentOutOfRangeException>(() => memory.ReadBytes(address, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => memory.WriteBytes(address, [8, 9]));
        Assert.Equal(original, memory.ReadBytes(0, 4));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void InvalidReadLengthsAreRejected(int length)
    {
        IPhysicalMemory memory = new PhysicalMemory(4);

        Assert.Throws<ArgumentOutOfRangeException>(() => memory.ReadBytes(1, length));
    }

    [Fact]
    public void ResetClearsEveryByte()
    {
        IPhysicalMemory memory = new PhysicalMemory(4);
        memory.WriteBytes(0, [1, 2, 3, 4]);

        memory.Reset();

        Assert.Equal(4, memory.Capacity);
        Assert.Equal(new byte[4], memory.ReadBytes(0, 4));
    }

    [Fact]
    public void ReadBytesReturnsAnIndependentCopy()
    {
        IPhysicalMemory memory = new PhysicalMemory(2);
        memory.WriteBytes(0, [1, 2]);

        byte[] result = memory.ReadBytes(0, 2);
        result[0] = 9;
        memory.WriteByte(1, 8);

        Assert.Equal(new byte[] { 1, 8 }, memory.ReadBytes(0, 2));
        Assert.Equal(new byte[] { 9, 2 }, result);
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(2UL)]
    [InlineData(4UL)]
    public void EmptyRangesAreValidThroughCapacity(ulong address)
    {
        IPhysicalMemory memory = new PhysicalMemory(4);
        byte[] original = [1, 2, 3, 4];
        memory.WriteBytes(0, original);

        Assert.Empty(memory.ReadBytes(address, 0));
        memory.WriteBytes(address, []);

        Assert.Equal(original, memory.ReadBytes(0, 4));
    }

    [Theory]
    [InlineData(5UL)]
    [InlineData(ulong.MaxValue)]
    public void EmptyRangesBeyondCapacityAreRejected(ulong address)
    {
        IPhysicalMemory memory = new PhysicalMemory(4);

        Assert.Throws<ArgumentOutOfRangeException>(() => memory.ReadBytes(address, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => memory.WriteBytes(address, []));
    }
}
