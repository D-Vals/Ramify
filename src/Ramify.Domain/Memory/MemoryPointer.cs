#nullable enable

using System;

namespace Ramify.Domain.Memory;

public sealed class MemoryPointer
{
    private MemoryPointer(MemoryValueKind elementKind)
    {
        if (!Enum.IsDefined(elementKind))
        {
            throw new ArgumentOutOfRangeException(nameof(elementKind));
        }

        ElementKind = elementKind;
    }

    internal MemoryPointer(ulong address, MemoryValueKind elementKind,
        object simulationIdentity, MemoryRegionType region, ulong objectId,
        ulong objectBase) : this(elementKind)
    {
        ArgumentNullException.ThrowIfNull(simulationIdentity);
        ArgumentOutOfRangeException.ThrowIfZero(objectId);
        ArgumentOutOfRangeException.ThrowIfZero(objectBase);
        ArgumentOutOfRangeException.ThrowIfLessThan(address, objectBase);
        if (region is not (MemoryRegionType.Heap or MemoryRegionType.Stack))
        {
            throw new ArgumentOutOfRangeException(nameof(region));
        }

        Address = address;
        SimulationIdentity = simulationIdentity;
        Region = region;
        ObjectId = objectId;
        ObjectBase = objectBase;
    }

    public ulong Address { get; }
    public MemoryValueKind ElementKind { get; }
    public bool IsNull => Address == 0;

    internal object? SimulationIdentity { get; }
    internal MemoryRegionType? Region { get; }
    internal ulong ObjectId { get; }
    internal ulong ObjectBase { get; }

    public static MemoryPointer Null(MemoryValueKind elementKind) => new(elementKind);
}
