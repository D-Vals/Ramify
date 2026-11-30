# RAM-005 — Heap Allocator

**Status:** Approved  
**Layer:** Domain  
**Dependencies:** ADR-001, RAM-002, RAM-003, RAM-004

## 1. Objective

Implement stateful heap allocation and deallocation using interchangeable allocation strategies while preserving heap partition invariants and separating allocation metadata from physical byte storage.

## 2. Components

- `IHeapAllocator`: Public heap management contract.
- `HeapAllocator`: Concrete implementation coordinating memory blocks, allocation records and allocation strategies.

## 3. Construction

The allocator accepts an IMemoryLayout and an IAllocationStrategy through constructor injection.

The heap boundaries are obtained from the supplied memory layout.

The initial heap consists of one free MemoryBlock covering the entire Heap region.

## 4. Internal State

- An address-ordered List of MemoryBlock objects.
- A Dictionary mapping allocation IDs to active AllocationRecord objects.
- A monotonically increasing allocation identity counter.
- An injected allocation strategy.
- Immutable heap boundaries.

Allocation IDs begin at 1 and must never be reused during the allocator's lifetime, including after reset.

## 5. Functional Requirements

### Allocation

- RAM-005.1: Accept positive allocation sizes.
- RAM-005.2: Delegate free block selection to the injected strategy.
- RAM-005.3: Return null when no suitable contiguous block exists.
- RAM-005.4: Allocate from the beginning of the selected free block.
- RAM-005.5: Generate a unique allocation ID for each successful allocation.
- RAM-005.6: Create the corresponding AllocationRecord.
- RAM-005.7: Split the selected block when its length exceeds the requested size.
- RAM-005.8: Replace exact-size blocks without creating empty remainder blocks.
- RAM-005.9: Use byte-granular allocation; requested and allocated sizes are identical.

### Deallocation

- RAM-005.10: Release active allocations by allocation ID.
- RAM-005.11: Remove the corresponding active allocation record.
- RAM-005.12: Convert the occupied block into a free block.
- RAM-005.13: Automatically coalesce adjacent free blocks on both sides.
- RAM-005.14: Return false for unknown or previously released allocation IDs.
- RAM-005.15: Return true after successful deallocation.

### State Management

- RAM-005.16: Expose immutable snapshots of blocks and active allocations.
- RAM-005.17: Reset the heap to its initial free partition.
- RAM-005.18: Preserve the allocation identity counter across resets.
- RAM-005.19: Preserve physical memory contents during allocation, deallocation and reset.
- RAM-005.20: Preserve allocator state when an operation fails due to invalid input, insufficient memory or invalid strategy results.

## 6. Invariants

- Blocks must remain ordered by ascending starting address.
- Blocks must completely partition the Heap region.
- Blocks must not overlap or leave gaps.
- All block lengths must be positive.
- All blocks must remain within heap boundaries.
- No adjacent free blocks may remain after deallocation.
- Each occupied block must reference exactly one active allocation.
- Each active allocation must correspond to exactly one occupied block.
- Allocation and block addresses and sizes must agree.
- All allocation records must belong to the Heap region.
- Allocation identities must be positive and unique.
- Allocation identity arithmetic must not wrap around.
- The allocation strategy must not directly modify allocator state.
- Exposed snapshots must not permit external modification of internal state.

## 7. Exception Semantics

- ArgumentNullException: Null memory layout or allocation strategy.
- ArgumentOutOfRangeException: Nonpositive requested allocation size.
- InvalidOperationException: Strategy returns a block that is not an existing, sufficiently large free block in the supplied collection.
- InvalidOperationException: Allocation identity space is exhausted.

Expected allocation failures:

- Insufficient contiguous memory: Return null.
- Unknown, zero or previously released allocation ID: Return false.

Expected failures must not modify allocator state or consume allocation IDs.

## 8. Acceptance Criteria

1. Initial heap consists of one correctly bounded free block.
2. Custom heap boundaries are respected.
3. Successful allocation creates an occupied block and allocation record.
4. Partial allocation splits the selected free block correctly.
5. Exact-size allocation creates no remainder.
6. Multiple allocations receive distinct increasing identities.
7. Allocation respects First Fit and Best Fit selection.
8. Insufficient contiguous memory returns null without modifying state.
9. Invalid allocation sizes are rejected.
10. Successful deallocation removes the active allocation record.
11. Deallocation coalesces with the preceding free block.
12. Deallocation coalesces with the following free block.
13. Deallocation coalesces with free blocks on both sides.
14. Unknown and previously released IDs return false.
15. Releasing all allocations restores one free block.
16. Reset restores the initial partition and clears active allocations.
17. Allocation identities are not reused after reset.
18. Exposed snapshots cannot modify internal state.
19. Previously obtained snapshots remain unchanged after subsequent operations.
20. Invalid constructor arguments are rejected.
21. Invalid strategy results are rejected without modifying state.
22. Heap partition and allocation correspondence invariants hold throughout sequences of operations.
23. Allocation identities cannot wrap around.
24. All previous Domain tests continue passing.

## 9. Out of Scope

- Physical byte storage and modification.
- Alignment and padding.
- Stack and static memory allocation.
- Runtime allocation strategy switching.
- Pointer provenance.
- Allocation history.
- Process ownership.
- Thread safety.
- Virtual memory.
- Visualization and persistence.