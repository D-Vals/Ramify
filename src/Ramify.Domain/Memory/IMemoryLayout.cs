namespace Ramify.Domain.Memory;

public interface IMemoryLayout
{
    
    /* Methods to manage the memory
        - Get the cspace of the memory region
        - Check the Regions of the memory
        - Resolving the address*/
    
    int Capacity { get; }

    IReadOnlyList<MemoryRegion> Regions { get; }

    MemoryRegion GetRegion(MemoryRegionType type);

    MemoryRegion ResolveAddress(ulong address);

}