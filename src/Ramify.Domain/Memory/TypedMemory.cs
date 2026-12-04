#nullable enable

using System.Buffers.Binary;
using Ramify.Domain.Allocation;
using static Ramify.Domain.Memory.MemoryFaultCode;

namespace Ramify.Domain.Memory;

internal sealed class TypedMemory(IPhysicalMemory physical, IMemoryLayout layout, IHeapAllocator heap) : ITypedMemory
{
    private readonly object _identity = new();
    private readonly MemoryRegion _stack = layout.GetRegion(MemoryRegionType.Stack);
    private readonly bool[] _initialized = new bool[physical.Capacity];
    private readonly Dictionary<ulong, (ulong Start, int Length)> _slots = [];
    private readonly Dictionary<ulong, AllocationRecord> _heapObjects = [];
    private readonly Dictionary<ulong, MemoryPointer> _pointers = [];
    private ulong? _stackTop;
    private ulong _lastStackId;

    internal static int Size(MemoryValueKind kind) => kind switch
    {
        MemoryValueKind.Char8 => 1,
        MemoryValueKind.Int32 => 4,
        MemoryValueKind.Pointer64 => 8,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    internal bool StackFits(MemoryValueKind kind) => StackStart(kind) >= _stack.Start;

    private ulong StackStart(MemoryValueKind kind)
    {
        ulong size = (ulong)Size(kind);
        ulong top = _stackTop ?? _stack.End;
        return top >= size ? (top - size) / size * size : 0;
    }

    public MemoryResult<MemoryPointer> AllocateStack(MemoryValueKind slotKind)
    {
        ulong start = StackStart(slotKind);
        int size = Size(slotKind);
        if (start < _stack.Start)
        {
            return MemoryResult<MemoryPointer>.Failure(new(StackExhausted, null, size));
        }

        ulong id = checked(_lastStackId + 1);
        _slots.Add(id, (start, size));
        _lastStackId = id;
        _stackTop = start;
        return MemoryResult<MemoryPointer>.Success(new(start, slotKind, _identity, MemoryRegionType.Stack, id, start));
    }

    internal AllocationRecord? AllocateManual(int bytes)
    {
        var record = heap.Allocate(bytes);
        if (record is not null)
        {
            ClearMetadata(record.Start, record.AllocatedSize);
            _heapObjects.Add(record.Id, record);
        }
        return record;
    }

    public MemoryResult<MemoryPointer> AllocateHeap(int bytes, MemoryValueKind elementKind)
    {
        _ = Size(elementKind);
        if (bytes <= 0) return MemoryResult<MemoryPointer>.Failure(new(InvalidAllocationSize, null, null));
        var record = AllocateManual(bytes);
        return record is null
            ? MemoryResult<MemoryPointer>.Failure(new(HeapExhausted, null, bytes))
            : MemoryResult<MemoryPointer>.Success(new(record.Start, elementKind, _identity,
                MemoryRegionType.Heap, record.Id, record.Start));
    }

    internal bool FreeManual(ulong id)
    {
        var record = HeapObject(id);
        if (record is null || !heap.Free(id)) return false;
        _heapObjects.Remove(id);
        ClearMetadata(record.Start, record.AllocatedSize);
        return true;
    }

    public MemoryFault? Free(MemoryPointer pointer)
    {
        ArgumentNullException.ThrowIfNull(pointer);
        if (pointer.IsNull) return null;
        if (!ReferenceEquals(pointer.SimulationIdentity, _identity) ||
            pointer.Region != MemoryRegionType.Heap || pointer.Address != pointer.ObjectBase)
        {
            return new(InvalidFree, pointer.Address, null);
        }

        return FreeManual(pointer.ObjectId) ? null : new(DoubleFree, pointer.Address, null);
    }

    internal void Reset()
    {
        physical.Reset();
        heap.Reset();
        Array.Clear(_initialized);
        _slots.Clear();
        _heapObjects.Clear();
        _pointers.Clear();
        _stackTop = null;
    }

    public MemoryResult<MemoryPointer> Offset(MemoryPointer pointer, long elementOffset)
    {
        ArgumentNullException.ThrowIfNull(pointer);
        if (pointer.IsNull) return MemoryResult<MemoryPointer>.Failure(new(NullPointerArithmetic, 0, null));
        var fault = ResolveObject(pointer, out var bounds);
        if (fault is not null) return MemoryResult<MemoryPointer>.Failure(fault);
        Int128 next = (Int128)pointer.Address + (Int128)elementOffset * Size(pointer.ElementKind);
        if (next < bounds.Start || next > bounds.Start + (ulong)bounds.Length)
        {
            return MemoryResult<MemoryPointer>.Failure(new(AllocationBoundary, pointer.Address, null));
        }

        return MemoryResult<MemoryPointer>.Success(new((ulong)next, pointer.ElementKind, _identity,
            pointer.Region!.Value, pointer.ObjectId, pointer.ObjectBase));
    }

    public MemoryFault? ValidateAddress(MemoryPointer address)
    {
        ArgumentNullException.ThrowIfNull(address);
        int size = Size(address.ElementKind);
        ulong start = address.Address;
        if (address.IsNull) return new(NullDereference, 0, size);
        if (start >= (ulong)physical.Capacity || (ulong)size > (ulong)physical.Capacity - start)
            return new(PhysicalOutOfBounds, start, size);
        var region = layout.ResolveAddress(start);
        if (region.Type is MemoryRegionType.Reserved or MemoryRegionType.Static ||
            region.Type != address.Region || !region.Contains(start, size))
            return new(RegionProtection, start, size);
        var fault = ResolveObject(address, out var bounds);
        if (fault is not null) return fault with { Length = size };
        if (start < bounds.Start || start + (ulong)size > bounds.Start + (ulong)bounds.Length)
            return new(AllocationBoundary, start, size);
        return start % (ulong)size == 0 ? null : new(InvalidAlignment, start, size);
    }

    public MemoryResult<MemoryValue> Read(MemoryPointer address)
    {
        var fault = ValidateAddress(address);
        if (fault is not null) return MemoryResult<MemoryValue>.Failure(fault);
        int size = Size(address.ElementKind);
        if (_initialized.AsSpan((int)address.Address, size).Contains(false))
            return MemoryResult<MemoryValue>.Failure(new(UninitializedRead, address.Address, size));
        var bytes = physical.ReadBytes(address.Address, size);
        if (address.ElementKind == MemoryValueKind.Pointer64)
        {
            return _pointers.TryGetValue(address.Address, out var pointer) &&
                pointer.Address == BinaryPrimitives.ReadUInt64LittleEndian(bytes)
                ? MemoryResult<MemoryValue>.Success(MemoryValue.FromPointer(pointer))
                : MemoryResult<MemoryValue>.Failure(new(InvalidProvenance, address.Address, size));
        }

        return MemoryResult<MemoryValue>.Success(address.ElementKind == MemoryValueKind.Char8
            ? MemoryValue.FromChar8(bytes[0])
            : MemoryValue.FromInt32(BinaryPrimitives.ReadInt32LittleEndian(bytes)));
    }

    public MemoryFault? Write(MemoryPointer address, MemoryValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var fault = ValidateAddress(address);
        if (fault is not null) return fault;
        int size = Size(address.ElementKind);
        if (address.ElementKind != value.Kind ||
            (value.Pointer is { IsNull: false } pointer && !ReferenceEquals(pointer.SimulationIdentity, _identity)))
            return new(InvalidProvenance, address.Address, size);

        Span<byte> bytes = stackalloc byte[8];
        if (value.Pointer is { } target) BinaryPrimitives.WriteUInt64LittleEndian(bytes, target.Address);
        else if (value.Kind == MemoryValueKind.Int32) BinaryPrimitives.WriteInt32LittleEndian(bytes, value.Scalar!.Value);
        else bytes[0] = (byte)value.Scalar!.Value;
        ClearMetadata(address.Address, size);
        physical.WriteBytes(address.Address, bytes[..size]);
        _initialized.AsSpan((int)address.Address, size).Fill(true);
        if (value.Pointer is { } stored) _pointers.Add(address.Address, stored);
        return null;
    }

    internal bool IsLive(MemoryPointer pointer) => !pointer.IsNull && ResolveObject(pointer, out _) is null;

    internal int? HeapLength(MemoryPointer pointer) => pointer.Region == MemoryRegionType.Heap &&
        ResolveObject(pointer, out var bounds) is null ? bounds.Length : null;

    private void ClearMetadata(ulong start, int size)
    {
        _initialized.AsSpan((int)start, size).Clear();
        foreach (var slot in _pointers.Keys)
        {
            if (slot < start + (ulong)size && start < slot + 8) _pointers.Remove(slot);
        }
    }

    private AllocationRecord? HeapObject(ulong id) => _heapObjects.GetValueOrDefault(id);

    private MemoryFault? ResolveObject(MemoryPointer pointer, out (ulong Start, int Length) bounds)
    {
        bounds = default;
        if (!ReferenceEquals(pointer.SimulationIdentity, _identity))
            return new(InvalidProvenance, pointer.Address, null);
        if (pointer.Region == MemoryRegionType.Stack)
        {
            if (_slots.TryGetValue(pointer.ObjectId, out bounds) && bounds.Start == pointer.ObjectBase) return null;
            return new(StaleStackReference, pointer.Address, null);
        }

        var record = HeapObject(pointer.ObjectId);
        if (record is null) return new(UseAfterFree, pointer.Address, null);
        if (record.Start != pointer.ObjectBase) return new(InvalidProvenance, pointer.Address, null);
        bounds = (record.Start, record.AllocatedSize);
        return null;
    }
}
