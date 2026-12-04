#nullable enable

using System;

namespace Ramify.Domain.Memory;

public sealed class MemoryValue
{
    private MemoryValue(MemoryValueKind kind, int? scalar, MemoryPointer? pointer)
    {
        Kind = kind;
        Scalar = scalar;
        Pointer = pointer;
    }

    public MemoryValueKind Kind { get; }
    public int? Scalar { get; }
    public MemoryPointer? Pointer { get; }

    public static MemoryValue FromInt32(int value) => new(MemoryValueKind.Int32, value, null);

    public static MemoryValue FromChar8(byte value) => new(MemoryValueKind.Char8, value, null);

    public static MemoryValue FromPointer(MemoryPointer value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new MemoryValue(MemoryValueKind.Pointer64, null, value);
    }
}
