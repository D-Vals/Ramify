# RAM-006 — Simulation Application Service

**Status:** Approved  
**Layer:** Application  
**Dependencies:** RAM-001 through RAM-005

## 1. Objective

Coordinate physical memory, logical memory layout, heap allocation and allocation strategy selection through a synchronized application service suitable for consumption by a web presentation layer.

## 2. Components

- IMemorySimulationService: Public application contract.
- MemorySimulationService: Simulation orchestration.
- SwitchableAllocationStrategy: Internal strategy dispatcher implementing IAllocationStrategy.
- AllocationStrategyType: Supported strategy enumeration.
- Simulation DTOs: Independent representations of simulation state.
- SimulationOperationResult: Result of an allocation or deallocation operation.

## 3. Simulation Lifecycle

- Maintain one in-memory simulation instance for the local prototype.
- Initialize physical memory and layout with matching capacities.
- Use First Fit as the default allocation strategy.
- Maintain simulation state across service calls.
- Synchronize all public operations using a private lock.
- Do not expose mutable Domain components to consumers.

## 4. Functional Requirements

- RAM-006.1: Retrieve a complete simulation snapshot.
- RAM-006.2: Allocate heap memory using the selected strategy.
- RAM-006.3: Release heap allocations by identity.
- RAM-006.4: Switch between First Fit and Best Fit without losing existing allocations.
- RAM-006.5: Reset physical memory and heap allocation metadata.
- RAM-006.6: Preserve the selected strategy across reset.
- RAM-006.7: Preserve allocation identity progression across reset.
- RAM-006.8: Return an updated snapshot with every successful mutation.
- RAM-006.9: Return an unchanged-state snapshot with expected allocation or deallocation failures.
- RAM-006.10: Calculate heap utilization statistics.
- RAM-006.11: Ensure mutation results and their associated snapshots are captured within the same synchronization boundary.

## 5. Snapshot Requirements

The complete snapshot contains:

- Physical memory capacity.
- Independent physical memory byte buffer.
- Logical memory region boundaries.
- Heap block metadata.
- Active allocation records.
- Selected allocation strategy.
- Total heap capacity.
- Allocated heap bytes.
- Free heap bytes.
- Largest contiguous free block.
- Active allocation count.

The byte buffer must be a defensive copy.

Collection properties must expose independent, read-only snapshots.

Allocation identities must be represented as decimal strings in transferable DTOs to preserve precision in JavaScript clients.

## 6. Client-Server Efficiency

- Represent physical memory as a contiguous byte buffer rather than per-byte objects.
- Support compact Base64 serialization through the presentation layer.
- Represent allocation and region metadata using address ranges.
- Do not generate visualization-specific objects for individual bytes.
- Do not include HTML, CSS or presentation colors in application DTOs.
- Return updated state with mutation results to avoid redundant retrieval requests.
- Keep static layout information logically separate from dynamic state so future transport contracts can omit unchanged data.
- Do not introduce network dependencies into the Application layer.

## 7. Failure Semantics

- Nonpositive allocation size: ArgumentOutOfRangeException.
- Undefined allocation strategy: ArgumentOutOfRangeException.
- Insufficient contiguous heap memory: Unsuccessful operation result.
- Unknown, zero or previously released allocation ID: Unsuccessful operation result.

Expected operation failures must preserve simulation state.

## 8. Acceptance Criteria

1. Default simulation contains 4096 bytes and the default memory layout.
2. Initial strategy is First Fit.
3. Initial heap is completely free.
4. Allocation returns a successful result and consistent updated snapshot.
5. Insufficient memory returns an unsuccessful result without changing state.
6. Deallocation returns a successful result and consistent updated snapshot.
7. Invalid allocation identities return an unsuccessful result.
8. Strategy switching preserves allocations and allocation identities.
9. Subsequent allocations use the newly selected strategy.
10. Reset clears physical bytes and active heap allocations.
11. Reset preserves strategy selection and allocation identity progression.
12. Snapshot collections and byte buffers cannot modify internal simulation state.
13. Previously obtained snapshots remain independent of subsequent operations.
14. Heap statistics accurately reflect allocation and deallocation.
15. Concurrent operations preserve simulation invariants.
16. Invalid inputs are rejected.
17. Allocation identities are transferred without numeric precision loss.
18. All previous Domain tests continue passing.

## 9. Out of Scope

- HTTP controllers and transport-specific status codes.
- Authentication and authorization.
- Persistence and databases.
- Multiple simulation sessions.
- Interpreter execution.
- Stack and static memory allocation.
- Incremental network updates.
- WebSockets and SignalR.
- Frontend rendering.