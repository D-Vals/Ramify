#nullable enable

namespace Ramify.Domain.Memory;

public enum MemoryValueKind { Int32, Char8, Pointer64 }
public enum MemoryFaultCode
{
    NullDereference, PhysicalOutOfBounds, RegionProtection, InvalidProvenance,
    UseAfterFree, StaleStackReference, AllocationBoundary, InvalidAlignment,
    UninitializedRead, NullPointerArithmetic, DoubleFree, InvalidFree,
    InvalidAllocationSize, StackExhausted, HeapExhausted
}

public sealed record MemoryFault(MemoryFaultCode Code, ulong? Address, int? Length);

public interface ITypedMemory
{
    MemoryResult<MemoryPointer> AllocateStack(MemoryValueKind slotKind);
    MemoryResult<MemoryPointer> AllocateHeap(int bytes, MemoryValueKind elementKind);
    MemoryResult<MemoryPointer> Offset(MemoryPointer pointer, long elementOffset);
    MemoryFault? ValidateAddress(MemoryPointer address);
    MemoryResult<MemoryValue> Read(MemoryPointer address);
    MemoryFault? Write(MemoryPointer address, MemoryValue value);
    MemoryFault? Free(MemoryPointer pointer);
}
