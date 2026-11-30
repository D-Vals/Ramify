# RAM-004 — Allocation Strategies

**Status:** Approved  
**Layer:** Domain  
**Dependencies:** RAM-003  
**Design Pattern:** Strategy (GoF)

## 1. Objective

Provide interchangeable memory allocation strategies that select suitable free blocks independently of heap partition management and physical memory operations.

## 2. Components

- `IAllocationStrategy`: Common strategy contract.
- `FirstFitStrategy`: Selects the first suitable free block in ascending address order.
- `BestFitStrategy`: Selects the smallest suitable free block.

## 3. Functional Requirements

- RAM-004.1: Support interchangeable allocation strategies through a common interface.
- RAM-004.2: First Fit must select the first sufficiently large free block.
- RAM-004.3: Best Fit must select the smallest sufficiently large free block.
- RAM-004.4: Best Fit must resolve equal-sized candidates using the lowest starting address.
- RAM-004.5: Return null when no suitable block exists.
- RAM-004.6: Ignore occupied blocks.
- RAM-004.7: Support exact-size matches.
- RAM-004.8: Preserve the supplied collection and its elements.
- RAM-004.9: Reject invalid input arguments.

## 4. Preconditions and Invariants

- Requested sizes must be positive.
- The supplied collection must not be null.
- The caller guarantees valid, non-null memory blocks ordered by ascending starting address.
- A suitable block must be free and have a length greater than or equal to the requested size.
- Strategies must return an existing block from the supplied collection.
- Strategies must not maintain mutable allocation state.
- Strategies must not modify physical memory or allocation metadata.
- Both strategies must have O(n) worst-case time complexity and O(1) auxiliary space complexity.

## 5. Exception Semantics

- ArgumentNullException: Null block collection.
- ArgumentOutOfRangeException: Nonpositive requested size.
- No suitable block: Return null, not an exception.

## 6. Acceptance Criteria

1. First Fit selects the first suitable free block.
2. Best Fit selects the smallest suitable free block.
3. Best Fit resolves ties using the lowest starting address.
4. Both strategies ignore occupied blocks.
5. Both strategies support exact-size matches.
6. Both strategies return null for empty collections.
7. Both strategies return null when all blocks are occupied.
8. Both strategies return null when no free block is sufficiently large.
9. Both strategies reject nonpositive requested sizes.
10. Both strategies reject null collections.
11. Both strategies return the original selected block instance.
12. Neither strategy modifies the supplied collection or its elements.
13. Both strategies can be used interchangeably through IAllocationStrategy.
14. All previous Domain tests continue passing.

## 7. Out of Scope

- Block splitting and coalescing.
- Allocation identity generation.
- Heap partition validation.
- Alignment and padding.
- Physical memory operations.
- Deallocation.
- Additional allocation strategies.
- Visualization and persistence.