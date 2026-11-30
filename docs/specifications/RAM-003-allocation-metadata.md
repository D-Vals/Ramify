# RAM-003 — Allocation Metadata

**Status:** Approved  
**Layer:** Domain  
**Dependencies:** ADR-001, RAM-001, RAM-002

## 1. Objective

Represent contiguous memory blocks and active allocations independently of physical byte storage, allocation strategies and visualization.

## 2. Components

### MemoryBlock

An immutable sealed record representing a contiguous free or allocated memory block.

- `Start`: ulong
- `Length`: int
- `End`: ulong, computed exclusive ending address.
- `AllocationId`: nullable ulong.
- `IsFree`: bool, computed from the absence of an allocation ID.

### AllocationRecord

An immutable sealed record representing an active memory allocation.

- `Id`: ulong
- `Start`: ulong
- `RequestedSize`: int
- `AllocatedSize`: int
- `Region`: MemoryRegionType

## 3. Functional Requirements

- RAM-003.1: Represent free and allocated memory blocks.
- RAM-003.2: Associate occupied blocks with allocation identities.
- RAM-003.3: Distinguish requested allocation size from actual allocated size.
- RAM-003.4: Associate allocations with their logical memory region.
- RAM-003.5: Prevent invalid metadata construction.
- RAM-003.6: Provide immutable, value-based metadata.
- RAM-003.7: Calculate block ending addresses without arithmetic overflow.

## 4. Invariants

- Block lengths must be positive.
- Allocation IDs must be positive when present.
- A null allocation ID represents a free block.
- Requested and allocated sizes must be positive.
- Requested size must not exceed allocated size.
- Exclusive ending addresses must be representable as ulong.
- Allocations may belong to Static, Heap or Stack regions, but not Reserved.
- Metadata must not contain physical byte storage or visualization information.
- Allocation identity uniqueness and region containment are enforced by the responsible memory manager, not individual records.

## 5. Exception Semantics

Throw ArgumentOutOfRangeException for:

- Nonpositive block lengths.
- Zero allocation identities.
- Nonpositive allocation sizes.
- Requested size exceeding allocated size.
- Ending address arithmetic overflow.
- Undefined or Reserved allocation region types.

## 6. Acceptance Criteria

1. Valid free blocks can be constructed.
2. Valid occupied blocks can be constructed.
3. IsFree correctly reflects AllocationId.
4. End correctly represents the exclusive ending address.
5. Invalid lengths and allocation IDs are rejected.
6. Overflowing block and allocation boundaries are rejected.
7. Valid allocation records can be constructed.
8. Invalid requested and allocated sizes are rejected.
9. Invalid allocation region types are rejected.
10. Metadata properties cannot be externally modified.
11. Equivalent records exhibit value-based equality.
12. All previous Domain tests continue passing.

## 7. Out of Scope

- Allocation strategies.
- Allocation identity generation.
- Block splitting and coalescing.
- Heap partition management.
- Allocation history and deallocation.
- Physical memory modification.
- Process ownership.
- Variable names and data types.
- Pointer provenance.
- Visualization and persistence.