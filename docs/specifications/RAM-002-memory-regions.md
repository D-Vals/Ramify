# RAM-002 — Memory Regions

## Status

Approved specification.

## Layer

Domain.

## Dependencies

- RAM-001 — Physical Memory.
- ADR-001 — Memory Architecture.

## Objective

Introduce immutable logical subdivisions of the simulated physical address space without modifying physical memory or introducing allocation and access-control responsibilities.

## Components

- `MemoryRegionType`: identifies the category of a memory region.
- `MemoryRegion`: immutable value object representing a contiguous address range and its region type.
- `MemoryLayout`: maintains and validates the configured collection of memory regions.

## Functional Requirements

- RAM-002.1: Support Reserved, Static, Heap and Stack region types.
- RAM-002.2: Represent each region using its type, starting address and length.
- RAM-002.3: Derive the exclusive ending address from the starting address and length.
- RAM-002.4: Determine whether an individual address belongs to a region.
- RAM-002.5: Determine whether a contiguous address range belongs entirely to a region.
- RAM-002.6: Support configurable memory region sizes.
- RAM-002.7: Validate the complete layout against physical memory capacity.
- RAM-002.8: Resolve an individual physical address to its corresponding region.
- RAM-002.9: Retrieve a region by its type.
- RAM-002.10: Prevent external modification of region boundaries and the configured region collection.
- RAM-002.11: Provide the default 4096-byte memory layout.

## Default Configuration

| Region | Start (inclusive) | End (exclusive) | Length |
|---|---:|---:|---:|
| Reserved | 0 | 256 | 256 |
| Static | 256 | 1024 | 768 |
| Heap | 1024 | 3072 | 2048 |
| Stack | 3072 | 4096 | 1024 |

Custom configurations must explicitly provide region sizes appropriate to the selected physical memory capacity. Automatic proportional scaling is not required.


## Invariants

- Physical memory capacity must be positive.
- Every region must have a positive length.
- Every region must lie entirely within physical memory boundaries.
- Regions must not overlap.
- Regions must collectively cover the entire physical address space without gaps.
- Exactly one region of each supported type must exist.
- Regions must appear in ascending address order: Reserved, Static, Heap, Stack.
- Region boundaries and layout capacity must remain immutable after construction.
- All regions use half-open intervals: `[start, end)`.
- All address and range calculations must use overflow-safe arithmetic.
- Undefined region enumeration values are invalid.

## Range Semantics

An individual address belongs to a region when it is greater than or equal to the starting address and strictly less than the exclusive ending address.

A nonempty range belongs to a region only when all its bytes lie within that region.

An empty range belongs to a region when its starting address lies between the region's starting address and exclusive ending address, inclusive.

An empty range at a shared region boundary may therefore satisfy the containment conditions of both adjacent regions.

Individual address resolution must always identify exactly one region for valid physical addresses.

## Exceptions

Standard .NET exceptions shall be used at this level.

`ArgumentOutOfRangeException`:

- Nonpositive physical memory capacity.
- Nonpositive region length.
- Undefined region type.
- Region ending address cannot be represented without overflow.
- Negative range length.
- Address resolution requested outside physical memory.

`ArgumentException`:

- Overlapping regions.
- Missing or duplicate region types.
- Gaps between regions.
- Regions extending beyond physical memory.
- Incorrect region ordering.

`ArgumentNullException`:

- Null region collection supplied during layout construction.

Containment queries for nonnegative ranges outside a region must return false rather than throw an exception.

## Acceptance Criteria

1. The default layout contains the four specified regions.
2. Valid custom layouts can be constructed.
3. Nonpositive capacities and region lengths are rejected.
4. Overlapping regions are rejected.
5. Layouts containing gaps are rejected.
6. Missing and duplicate region types are rejected.
7. Undefined region types are rejected.
8. Regions extending beyond physical capacity are rejected.
9. Incorrect region ordering is rejected.
10. Overflowing region boundaries are rejected.
11. Every valid physical address resolves to exactly one region.
12. Region boundary addresses resolve correctly.
13. Invalid physical addresses are rejected during address resolution.
14. Regions can be retrieved by type.
15. Individual address containment follows half-open interval semantics.
16. Range containment correctly handles valid, invalid, cross-boundary and empty ranges.
17. Negative range lengths are rejected.
18. External modification of the supplied region collection cannot modify an established layout.
19. Consumers cannot mutate the layout through its exposed region collection.
20. RAM-001 remains unchanged and its existing tests continue to pass.

## Out of Scope

- Physical memory reads and writes.
- Allocation and ownership metadata.
- Heap allocation strategies.
- Stack allocation and stack frames.
- Access permissions and violation policies.
- Dynamic region resizing.
- Virtual memory and paging.
- Persistence and visualization.

## Testing

Implement xUnit tests in `Ramify.Domain.Tests` covering all acceptance criteria.

No external dependencies are required.