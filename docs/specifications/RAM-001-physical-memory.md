# RAM-001 — Physical Memory

**Status:** Approved specification  
**Layer:** Domain  
**Dependencies:** None  
**Related decisions:** ADR-001

## Objective

Implement an independent byte-addressable memory component representing the physical storage of a Ramify simulation.

## Functional requirements

- RAM-001.1: Memory uses a contiguous byte array.
- RAM-001.2: Memory capacity is configurable and immutable after construction.
- RAM-001.3: Default capacity is 4096 bytes.
- RAM-001.4: All bytes initialize to zero.
- RAM-001.5: Support reading and writing individual bytes.
- RAM-001.6: Support reading and writing contiguous byte ranges.
- RAM-001.7: Support resetting all bytes to zero.
- RAM-001.8: Reject operations outside physical memory boundaries.
- RAM-001.9: Invalid write operations must not partially modify memory.
- RAM-001.10: External consumers must not receive mutable access to the backing array.

## Invariants

- Capacity must be positive.
- Valid individual byte addresses satisfy `0 <= address < capacity`.
- Nonempty ranges must remain entirely within physical memory.
- Empty ranges are valid at addresses from zero through capacity.
- Address arithmetic must not silently overflow.
- Physical memory must remain independent of higher-level simulation components.

## Acceptance criteria

1. Default memory contains 4096 zero-initialized bytes.
2. Custom positive capacities are supported.
3. Invalid capacities are rejected.
4. Individual bytes can be written and retrieved.
5. Contiguous ranges can be written and retrieved.
6. The first and last byte addresses are accessible.
7. Addresses beyond capacity are rejected.
8. Invalid ranges are rejected without modifying memory.
9. Overflowing address calculations are rejected.
10. Reset restores every byte to zero.
11. Returned byte collections cannot mutate the underlying memory.
12. Empty ranges follow the defined boundary rules.

## Out of scope

- Heap allocation.
- Stack management.
- Allocation metadata.
- Pointer semantics.
- Endianness.
- Typed values.
- Interpreter integration.
- Memory violation policies.
- Persistence.
- Visualization.

## Exceptions

Standard .NET exceptions shall be used at this level.

The following conditions must throw `ArgumentOutOfRangeException`:

- Memory capacity is zero or negative.
- An individual byte address is greater than or equal to memory capacity.
- The requested read length is negative.
- A requested range extends beyond physical memory boundaries.

Empty ranges are valid when their starting address is less than or equal to memory capacity.

All address and range calculations must use overflow-safe arithmetic and validation.

Invalid write operations must be rejected before modifying any underlying bytes.

Physical memory enforces physical boundaries; the memory access manager interprets simulated violations.

## Verification

Implement corresponding xUnit tests in `Ramify.Domain.Tests`.

All tests must pass before the feature is considered complete.