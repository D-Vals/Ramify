#nullable enable

namespace Ramify.Domain.Memory;

public sealed class PhysicalMemory : IPhysicalMemory
{
    private readonly byte[] _bytes;

    public PhysicalMemory(int capacity = 4096)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _bytes = new byte[capacity];
    }

    public int Capacity => _bytes.Length;

    public byte ReadByte(ulong address) => _bytes[GetRangeStart(address, 1)];

    public void WriteByte(ulong address, byte value)
    {
        _bytes[GetRangeStart(address, 1)] = value;
    }

    public byte[] ReadBytes(ulong address, int length)
    {
        return _bytes.AsSpan(GetRangeStart(address, length), length).ToArray();
    }

    public void WriteBytes(ulong address, ReadOnlySpan<byte> data)
    {
        data.CopyTo(_bytes.AsSpan(GetRangeStart(address, data.Length), data.Length));
    }

    public void Reset() => Array.Clear(_bytes);

    private int GetRangeStart(ulong address, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(address, (ulong)Capacity);

        int start = (int)address;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Capacity - start);
        return start;
    }
}
