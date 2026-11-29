# ADR-001 — Simulated Memory Architecture

**Status:** Accepted

## Context

Ramify requires an extensible, deterministic memory simulation engine that accurately demonstrates memory-management concepts while remaining independent of the interpreter, persistence and presentation layers.

## Decisions

### Physical memory

- Use a contiguous `byte[]` as backing storage.
- Default capacity: 4096 bytes.
- Capacity is configurable at construction.
- Initialize all bytes to zero.
- Use `ulong` for simulated addresses and validated array indices internally.
- Represent address ranges as half-open intervals `[start, end)`.
- Physical memory must remain independent of allocation metadata, data types, endianness and interpreter state.

### Allocation metadata

- Represent allocations through range-based metadata rather than per-byte metadata.
- Separate allocation records, memory blocks, symbols and visualization state.
- Preserve underlying bytes after deallocation.
- Allocation blocks must not overlap or exceed their managed region.
- Block collections that partition a region must account for its entire capacity.
- Merge adjacent free blocks when immediate coalescing is enabled.
- First Fit and Best Fit are mandatory MVP allocation strategies.

### Simulated architecture

- Use a simplified 64-bit architecture.
- Default to little-endian encoding.
- Represent simulated pointers using 64-bit numerical addresses.
- Maintain pointer type information and provenance separately from encoded pointer bytes.
- Define type sizes and alignment through architecture-specific descriptors.

### Memory regions

- Use fixed, configurable region boundaries for the MVP.
- Heap allocations grow toward higher addresses.
- Stack allocations grow toward lower addresses.
- Region boundaries must never overlap.

### Memory violations

- Strict mode is the default.
- Diagnostic and unsafe simulation policies may be introduced incrementally.
- Represent simulated memory violations through domain events.
- Permit controlled corruption within simulated physical memory when the selected policy allows it.
- Never permit actual access outside the backing array.
- Allocator metadata invariants must remain intact.
- Simulated undefined behavior must not be presented as guaranteed real-world C behavior.

### Interpreter independence

- Physical memory must not depend on the interpreter.
- Execution state, symbol tables, type resolution and instruction processing remain separate from physical memory.
- Typed values are encoded and decoded by dedicated components.

## Consequences

The architecture supports independent testing, configurable memory capacity, multiple allocation strategies, controlled memory corruption and future architectural extensions.

Additional complexity will be required for provenance tracking, memory-access policies and coordination between simulation components.

These components will be introduced incrementally through approved feature specifications.