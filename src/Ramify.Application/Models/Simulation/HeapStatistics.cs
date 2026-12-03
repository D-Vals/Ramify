#nullable enable
namespace Ramify.Application.Models.Simulation;

public sealed record HeapStatistics(
    int Capacity, 
    int AllocatedBytes, 
    int FreeBytes, 
    int LargestFreeBlock, 
    int AllocationCount);