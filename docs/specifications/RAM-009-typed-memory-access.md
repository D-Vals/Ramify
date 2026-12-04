# RAM-009 — Typed memory access

- **Status** — Architecture approved. Amended specification and contract definitions Approved
- **Layer** — Domain, with Application coordination and Presentation visualization
- **Dependencies** — ADR-001, RAM-001 through RAM-008, WEB-001, WEB-002

## Memory model

Keep the existing contiguous physical byte buffer and four half-open memory regions. Reuse the existing heap allocator and both allocation strategies. Apply type encoding, access validation, and diagnostics through a separate typed layer. Keep symbols, allocation identity, initialization state and pointer provenance outside the physical buffer. Simulated addresses are integers in the modeled address space and never become host pointers.

| Type | Representation | Size | Alignment |
| --- | --- | ---: | ---: |
| `Int32` | Signed two's-complement integer, little-endian | 4 bytes | 4 bytes |
| `Char8` | Unsigned character byte, 0–255 | 1 byte | 1 byte |
| `Pointer64` | Unsigned simulated address, little-endian, with separate typed provenance | 8 bytes | 8 bytes |

Pointer address zero is null and never refers to Reserved. Non-null pointers carry their originating simulation, original object identity and base, and element type. The typed layer derives active bounds from the live object and checks the original identity. Heap and Stack identities are never reused within their respective regions in the same simulation, including across resets. Pointer copies preserve provenance. Stored pointers keep their provenance in metadata keyed by the owning object and exact pointer slot. Validate that metadata agrees with the encoded address on load. A write that overlaps a pointer slot invalidates its provenance unless it is a complete typed pointer write. Raw bytes alone confer no access authority, even when they happen to encode an active address.

## Allocation, alignment and initialization

- Stack allocation starts at the Stack region's exclusive end. For a request, subtract its size safely, align the tentative start downward, and commit the new stack position only if the full slot and any padding fit. Padding belongs to no object. Stack exhaustion emits a fault without advancing the stack position. RAM-010 uses one scope and retains its stack objects for inspection until reset or replacement.
- Heap allocation keeps the existing byte-granular policy. It adds no rounding, padding or implicit byte writes. A pointer returned for a byte-granular block may be unaligned for its element type. Allocation can still succeed, and a misaligned typed access then faults. The Guide must state that Ramify's `malloc` does not yet provide native C `malloc` alignment guarantees and that typed accesses at misaligned addresses fault.
- New Stack and Heap objects start logically uninitialized, including objects at addresses where the physical buffer contains retained data. A typed write marks only its covered bytes initialized. A typed read requires all bytes in the requested value to be initialized for the current object identity. Pointer reads also require valid pointer-slot metadata. Zero bytes written by reset do not initialize future objects.
- Allocation, release and reuse preserve physical bytes. Release invalidates the allocation's initialization and stored-pointer metadata. A stale alias retains its original identity and cannot acquire authority over a later allocation at the same address. No unbounded allocation history is required.
- Manual API operations and interpreter operations share one physical buffer, Heap allocator, allocation identity sequence, and lifetime bookkeeping per session. Every successful Heap allocation, from either path, introduces a new uninitialized object identified by the existing allocator ID. Under the same session lock, every successful release, including manual free by ID, removes that object's initialization and owned pointer-slot metadata. Aliases stored in other live objects remain readable as stale pointer values. They cannot access the released object or inherit the authority of a replacement allocation. A rejected manual free changes neither allocator nor typed metadata.
- Reset uses the shared session path. Under the same lock, reset physical bytes, clear live Heap and Stack objects and their initialization and pointer-slot metadata, and invalidate aliases to those objects. Preserve Heap and Stack identity progression. An accepted RAM-010 Load uses the same memory reset path. Legacy simulation snapshot reads and UI inspection remain raw, read-only views of physical bytes.

## Access and fault rules

Validate the entire access before reading or writing. Diagnose the first applicable condition in the following order. Use overflow-safe arithmetic before forming any range or computing a pointer offset.

| Code | Condition |
| --- | --- |
| `NULL_DEREFERENCE` | Attempted read or write through null |
| `PHYSICAL_OUT_OF_BOUNDS` | The address or complete range is outside physical memory or cannot be represented |
| `REGION_PROTECTION` | The range is in Reserved or Static, crosses a region boundary, or disagrees with the provenance region |
| `INVALID_PROVENANCE` | Missing or foreign provenance, invalid pointer encoding, or incompatible access type |
| `USE_AFTER_FREE` | The Heap allocation identity is inactive, or an alias from an earlier Heap lifetime is used |
| `STALE_STACK_REFERENCE` | The Stack object's lifetime has ended |
| `ALLOCATION_BOUNDARY` | A nonempty access is outside the identified object or crosses its exclusive end |
| `INVALID_ALIGNMENT` | The accessed address is not a multiple of the accessed type's alignment |
| `UNINITIALIZED_READ` | One or more requested bytes have not been initialized in this object's lifetime |

Pointer arithmetic is scaled by element size and may produce an address within the same object or exactly one past its end. An attempt to form an address outside that interval faults with `ALLOCATION_BOUNDARY`. Null arithmetic faults with `NULL_POINTER_ARITHMETIC`. Resolve provenance and lifetime before accepting an offset. A one-past pointer cannot be dereferenced or released. Read and write range checks must prevent both partial access and wraparound.

Address formation for a scalar lvalue uses the same checks as a typed access through alignment, including the complete scalar width and live provenance. It does not read bytes, require target initialization, mark bytes initialized, or emit a read event. A one-past pointer can be formed through pointer arithmetic but cannot form an addressable lvalue. The attempted lvalue receives the first applicable physical, region or object-boundary fault from the table. RAM-010 specifies evaluation order for address-of expressions.

Programmatic release accepts a live Heap base pointer or null. A null release is a no-op. An attempt to release an inactive Heap base alias yields `DOUBLE_FREE`, even if another allocation now occupies that address. Interior, one-past, foreign, and Stack pointers yield `INVALID_FREE`. Validate the allocation ID and both the original allocation base and current address before calling the existing allocator. Invalid operations leave bytes, allocation metadata, and Stack metadata unchanged. Positive Heap requests that cannot fit return an explicit exhaustion result so RAM-010 can supply its language-level behavior. Nonpositive requests fault with `INVALID_ALLOCATION_SIZE`. Stack exhaustion reports `STACK_EXHAUSTED`.

Expected faults carry a stable code, optional address, and access width when available. Successful accesses and faults can produce range-based diagnostic events. Keep IDs and byte data separate. The Application layer attaches source locations for interpreter calls. Region inspection continues to use physical snapshots and can show retained bytes even when a typed read would be prohibited.

## Proposed Domain contracts

The following definitions are for the developer to author and commit at the indicated paths. Keep the existing Domain contracts unchanged. After the commit, the agent implements the physical encoder, typed access validation, stack placement, lifetime bookkeeping, event collection, and the session wiring under the existing lock. Those internal behaviors are outside these contract definitions.

### `src/Ramify.Domain/Memory/ITypedMemory.cs`

```csharp
#nullable enable

namespace Ramify.Domain.Memory;

public enum MemoryValueKind { Int32, Char8, Pointer64 }
public enum MemoryFaultCode
{
    NullDereference, PhysicalOutOfBounds, RegionProtection, InvalidProvenance,
    UseAfterFree, StaleStackReference, AllocationBoundary, InvalidAlignment,
    UninitializedRead, NullPointerArithmetic, DoubleFree, InvalidFree,
    InvalidAllocationSize, StackExhausted, HeapExhausted
}

public sealed record MemoryFault(MemoryFaultCode Code, ulong? Address, int? Length);

public interface ITypedMemory
{
    MemoryResult<MemoryPointer> AllocateStack(MemoryValueKind slotKind);
    MemoryResult<MemoryPointer> AllocateHeap(int bytes, MemoryValueKind elementKind);
    MemoryResult<MemoryPointer> Offset(MemoryPointer pointer, long elementOffset);
    MemoryFault? ValidateAddress(MemoryPointer address);
    MemoryResult<MemoryValue> Read(MemoryPointer address);
    MemoryFault? Write(MemoryPointer address, MemoryValue value);
    MemoryFault? Free(MemoryPointer pointer);
}
```

### `src/Ramify.Domain/Memory/MemoryResult.cs`

```csharp
#nullable enable

using System;

namespace Ramify.Domain.Memory;

public sealed class MemoryResult<T> where T : class
{
    private MemoryResult(T? value, MemoryFault? fault)
    {
        Value = value;
        Fault = fault;
    }

    public T? Value { get; }
    public MemoryFault? Fault { get; }

    internal static MemoryResult<T> Success(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new MemoryResult<T>(value, null);
    }

    internal static MemoryResult<T> Failure(MemoryFault fault)
    {
        ArgumentNullException.ThrowIfNull(fault);
        return new MemoryResult<T>(null, fault);
    }
}
```

### `src/Ramify.Domain/Memory/MemoryPointer.cs`

```csharp
#nullable enable

using System;

namespace Ramify.Domain.Memory;

public sealed class MemoryPointer
{
    private MemoryPointer(MemoryValueKind elementKind)
    {
        if (!Enum.IsDefined(elementKind))
        {
            throw new ArgumentOutOfRangeException(nameof(elementKind));
        }

        ElementKind = elementKind;
    }

    internal MemoryPointer(ulong address, MemoryValueKind elementKind,
        object simulationIdentity, MemoryRegionType region, ulong objectId,
        ulong objectBase) : this(elementKind)
    {
        ArgumentNullException.ThrowIfNull(simulationIdentity);
        ArgumentOutOfRangeException.ThrowIfZero(objectId);
        ArgumentOutOfRangeException.ThrowIfZero(objectBase);
        ArgumentOutOfRangeException.ThrowIfLessThan(address, objectBase);
        if (region is not (MemoryRegionType.Heap or MemoryRegionType.Stack))
        {
            throw new ArgumentOutOfRangeException(nameof(region));
        }

        Address = address;
        SimulationIdentity = simulationIdentity;
        Region = region;
        ObjectId = objectId;
        ObjectBase = objectBase;
    }

    public ulong Address { get; }
    public MemoryValueKind ElementKind { get; }
    public bool IsNull => Address == 0;

    internal object? SimulationIdentity { get; }
    internal MemoryRegionType? Region { get; }
    internal ulong ObjectId { get; }
    internal ulong ObjectBase { get; }

    public static MemoryPointer Null(MemoryValueKind elementKind) => new(elementKind);
}
```

### `src/Ramify.Domain/Memory/MemoryValue.cs`

```csharp
#nullable enable

using System;

namespace Ramify.Domain.Memory;

public sealed class MemoryValue
{
    private MemoryValue(MemoryValueKind kind, int? scalar, MemoryPointer? pointer)
    {
        Kind = kind;
        Scalar = scalar;
        Pointer = pointer;
    }

    public MemoryValueKind Kind { get; }
    public int? Scalar { get; }
    public MemoryPointer? Pointer { get; }

    public static MemoryValue FromInt32(int value) => new(MemoryValueKind.Int32, value, null);

    public static MemoryValue FromChar8(byte value) => new(MemoryValueKind.Char8, value, null);

    public static MemoryValue FromPointer(MemoryPointer value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new MemoryValue(MemoryValueKind.Pointer64, null, value);
    }
}
```

`MemoryPointer.ElementKind` can describe a pointer storage slot internally. RAM-010 source code cannot form or handle a pointer to such a slot. `Read` and `Write` use the reference's element kind for size, alignment and validation. `ValidateAddress` checks the same address, width, region, lifetime and alignment without accessing bytes or changing metadata. The runtime applies additional source-level pointee type checks when assigning a pointer into a variable. Only Domain code can create non-null references. The Application and HTTP layers do not accept pointers supplied by clients.

## Physical memory visualization

- Replace the static Student label with **Diego Valdivia** as text only. Preserve layout, existing color tokens, CSP and keyboard navigation.
- Display a cell's hexadecimal address on hover and keyboard focus. The on-screen address must remain legible at every capacity and must not require hover access to inspect a cell. Keep the inspector and accessible gridcell labels accurate after every snapshot.
- Display nonzero physical bytes using uppercase two-digit hexadecimal text, with no inline text for zero. Hide inline byte text when the cell cannot display two legible characters. Keep the actual byte value available through the inspector and accessible grid labels, including when text is hidden.
- Decode the backend snapshot byte buffer and use it as the sole source of displayed values. Region and allocation state remain in the background, physical byte values are text, and events and faults use separate transient overlays. Reads and writes never replace region colors. Provide accessible text equivalents in the console or inspector. Inspection does not initialize memory, confer provenance, or invoke a programmatic read.
- Freeing or reallocating memory changes allocation state without erasing its rendered bytes. Reset zeroes bytes and clears stale overlays. Preserve WEB-002's expanded map, centered square visualization, bottom legend, capacity-dependent cell sizes, and incremental rendering. Keep source text, program values and diagnostics out of browser storage.

## Verification

1. Domain tests cover exact encodings and round trips for negative and extreme integers, character endpoints, and typed pointers. Verify size and alignment, unaligned reads and writes, null, overflow, physical range failure, region protection, and access crossing an object end. Verify one-past bounds, interior release, foreign provenance, and stale Heap and Stack identities.
2. Verify aligned downward Stack placement, padding, exhaustion and no state change after rejected requests at each supported capacity. Verify both allocation strategies retain their existing byte-granular behavior.
3. Verify unreadable uninitialized objects, partial initialization, pointer copies, and invalidation of overwritten pointer metadata. Write a nonzero pattern, release and reallocate the same interval, assert identical bytes from the physical snapshot, reject a typed read through both the stale alias and the new uninitialized object for their respective reasons, then overwrite and reset.
4. Application and HTTP tests through RAM-010 verify atomic state and diagnostic snapshots, retained-byte serialization, reset, and cross-session isolation. In a session with a retained interpreter alias, manually release its target, then allocate the same interval manually. Verify that the old alias is stale, retained bytes are visible, the replacement has a new allocator ID, and its typed initialization is empty. Exercise failed manual free and manual Reset. The existing allocation, deallocation and physical memory tests must continue to pass.
5. Browser checks cover all four map capacities, hover and keyboard labels, inline text visibility, zero inspection, and retained contents after free and reuse. Check contrast and reduced-motion behavior without changing the palette. Complete separate backend and frontend security audits with the batch.

## Decisions for approval

- `Char8` is unsigned and Static is protected from programmatic reads and writes in this batch. The language has no static declarations.
- The existing byte-granular allocator is preserved even when a later typed access would fail alignment. Guaranteed aligned Heap allocation would require a separate approved change to allocation semantics.
- Freed bytes remain inspectable, while strict runtime reads require initialized bytes in a live object. Encoded pointer bytes alone never restore provenance.
