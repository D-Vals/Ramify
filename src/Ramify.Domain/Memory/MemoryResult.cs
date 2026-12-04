#nullable enable

using System;

namespace Ramify.Domain.Memory;

public sealed class MemoryResult<T> where T : class
{
    private MemoryResult(T? value, MemoryFault? fault)
    {
        Value = value;
        Fault = fault;
    }

    public T? Value { get; }
    public MemoryFault? Fault { get; }

    internal static MemoryResult<T> Success(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new MemoryResult<T>(value, null);
    }

    internal static MemoryResult<T> Failure(MemoryFault fault)
    {
        ArgumentNullException.ThrowIfNull(fault);
        return new MemoryResult<T>(null, fault);
    }
}
