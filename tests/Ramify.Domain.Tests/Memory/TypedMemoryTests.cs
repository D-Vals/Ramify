#nullable enable

using Ramify.Domain.Allocation;
using Ramify.Domain.Allocation.Strategies;
using Ramify.Domain.Memory;

namespace Ramify.Domain.Tests.Memory;

public sealed class TypedMemoryTests
{
    private readonly PhysicalMemory _physical = new();
    private readonly TypedMemory _memory;

    public TypedMemoryTests()
    {
        var layout = new MemoryLayout();
        _memory = new TypedMemory(_physical, layout, new HeapAllocator(layout, new FirstFitStrategy()));
    }

    [Fact]
    public void ManualReleaseAndReuseRetainBytesButInvalidateOldAuthority()
    {
        var old = Assert.IsType<MemoryPointer>(_memory.AllocateHeap(4, MemoryValueKind.Int32).Value);
        Assert.Null(_memory.Write(old, MemoryValue.FromInt32(-2)));
        Assert.Equal(new byte[] { 254, 255, 255, 255 }, _physical.ReadBytes(old.Address, 4));
        Assert.Equal(-2, _memory.Read(old).Value?.Scalar);

        Assert.True(_memory.FreeManual(1));
        var fresh = Assert.IsType<MemoryPointer>(_memory.AllocateHeap(4, MemoryValueKind.Int32).Value);
        Assert.Equal(old.Address, fresh.Address);
        Assert.Equal(MemoryFaultCode.UseAfterFree, _memory.Read(old).Fault?.Code);
        Assert.Equal(MemoryFaultCode.DoubleFree, _memory.Free(old)?.Code);
        Assert.Equal(MemoryFaultCode.UninitializedRead, _memory.Read(fresh).Fault?.Code);
        Assert.Equal(new byte[] { 254, 255, 255, 255 }, _physical.ReadBytes(fresh.Address, 4));
        _memory.Reset();
        Assert.Equal(new byte[4], _physical.ReadBytes(fresh.Address, 4));
    }

    [Fact]
    public void PointerEncodingPreservesProvenanceAndOnePastIsNotAddressable()
    {
        var target = Assert.IsType<MemoryPointer>(_memory.AllocateHeap(8, MemoryValueKind.Int32).Value);
        var slot = Assert.IsType<MemoryPointer>(_memory.AllocateStack(MemoryValueKind.Pointer64).Value);
        Assert.Null(_memory.Write(slot, MemoryValue.FromPointer(target)));
        Assert.Equal(new byte[] { 0, 4, 0, 0, 0, 0, 0, 0 }, _physical.ReadBytes(slot.Address, 8));
        Assert.Same(target, _memory.Read(slot).Value?.Pointer);
        Assert.Null(_memory.ValidateAddress(target));
        var onePast = Assert.IsType<MemoryPointer>(_memory.Offset(target, 2).Value);
        Assert.Equal(MemoryFaultCode.AllocationBoundary, _memory.ValidateAddress(onePast)?.Code);
        Assert.Equal(MemoryFaultCode.InvalidFree, _memory.Free(onePast)?.Code);
        Assert.Equal(MemoryFaultCode.AllocationBoundary, _memory.Offset(target, long.MaxValue).Fault?.Code);
    }

    [Fact]
    public void StackAlignmentExhaustionAndNullChecksDoNotMutateState()
    {
        Assert.Equal(4095UL, _memory.AllocateStack(MemoryValueKind.Char8).Value?.Address);
        var next = Assert.IsType<MemoryPointer>(_memory.AllocateStack(MemoryValueKind.Pointer64).Value);
        Assert.Equal(4080UL, next.Address);
        for (int slot = 0; slot < 126; slot++) Assert.NotNull(_memory.AllocateStack(MemoryValueKind.Pointer64).Value);
        Assert.Equal(MemoryFaultCode.StackExhausted, _memory.AllocateStack(MemoryValueKind.Char8).Fault?.Code);
        Assert.Equal(MemoryFaultCode.NullDereference, _memory.ValidateAddress(MemoryPointer.Null(MemoryValueKind.Int32))?.Code);
        Assert.Null(_memory.Free(MemoryPointer.Null(MemoryValueKind.Int32)));
        _memory.Reset();
        Assert.Equal(MemoryFaultCode.StaleStackReference, _memory.ValidateAddress(next)?.Code);
    }
}
