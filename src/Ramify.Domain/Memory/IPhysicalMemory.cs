namespace Ramify.Domain.Memory;

// This interface is in charge of managing the simulated memory
public interface IPhysicalMemory
{
    
// Check the total available bytes
    int Capacity { get; }
    
// Read a certain byte    
    byte ReadByte(ulong address);

// Rewrite a certain byte    
    void WriteByte(ulong address, byte value);

// Read an array of bytes    
    byte[] ReadBytes(ulong address, int length);

// Rewrite an array of Bytes    
    void WriteBytes(ulong address, ReadOnlySpan<byte> data);

// Reset all the memory to its initial state    
    void Reset();

}