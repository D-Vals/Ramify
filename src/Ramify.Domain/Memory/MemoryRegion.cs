namespace Ramify.Domain.Memory;

public sealed record MemoryRegion
{
    // Define a region of the memory (its start, length and end) and check that their memory
    public MemoryRegion(MemoryRegionType type, ulong start, int length)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Undefined memory region type.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);

        ulong regionLength = (ulong)length;
        if (regionLength > ulong.MaxValue - start)
        {
            throw new ArgumentOutOfRangeException(
                nameof(length),
                length,
                "Region ending address overflows ulong.");
        }

        Type = type;
        Start = start;
        Length = length;
    }

    public MemoryRegionType Type { get; }

    public ulong Start { get; }

    public int Length { get; }

    public ulong End => Start + (ulong)Length;

    public bool Contains(ulong address)
    {
        return address >= Start && address < End;
    }

    public bool Contains(ulong address, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        if (address < Start || address > End)
        {
            return false;
        }

        return (ulong)length <= End - address;
    }
}