# RAM-008 — Configurable memory

- **Status** — Approved
- **Layers** — Application and Presentation
- **Dependencies** — ADR-001, RAM-001 through RAM-007, WEB-001

## Configurations

Support exactly the following capacities. All memory sizes are in bytes.

| Capacity | Grid | Reserved | Static | Heap | Stack |
| ---: | :---: | ---: | ---: | ---: | ---: |
| 64 | 8 × 8 | 4 | 12 | 32 | 16 |
| 256 | 16 × 16 | 16 | 48 | 128 | 64 |
| 1024 | 32 × 32 | 64 | 192 | 512 | 256 |
| 4096 | 64 × 64 | 256 | 768 | 2048 | 1024 |

4096 is the default. The Application layer owns the supported configurations. Reuse `PhysicalMemory`, `MemoryLayout` and `HeapAllocator`. Start Reserved at address zero. Derive each subsequent start from the previous exclusive end in Reserved, Static, Heap, Stack order. The four half-open ranges partition the entire memory space. The heap starts as one free block. Preserve deterministic allocation, splitting and coalescing behavior.

Every new simulation has zeroed bytes, an empty heap allocation registry, First Fit, and its own allocation identity sequence. Reset retains the current capacity, selected strategy and next allocation identity. Simulation operations remain synchronized and their returned snapshots remain atomic and independent.

## Creation API

- `POST /api/simulations` accepts an optional JSON object such as `{"capacity":256}`. An absent body, absent capacity, or null capacity selects 4096. Accept a JSON null body as an omitted request. Ignore unrelated object properties, including attempted client-supplied simulation IDs. Server-generated IDs remain authoritative.
- An explicit capacity must be a JSON integer in the supported set. Reject unsupported values, fractional values, numeric strings, malformed JSON, or non-object and non-null bodies with HTTP 400 and `INVALID_REQUEST`. Validate capacity before applying the session limit.
- Preserve HTTP 201, the Location header, and `CreateSimulationResponse`. Continue returning the existing snapshot DTOs, Base64 bytes and decimal-string allocation identities. Apply existing no-cache and sanitized-error behavior.
- At the session limit, return HTTP 409 and `SIMULATION_LIMIT_REACHED`. For an expired session, return the existing HTTP 404 and `SIMULATION_NOT_FOUND` response.
- Preserve the other RAM-007 routes and their status and result contracts. Controllers remain independent of Domain implementations.

## Registry and inactivity

- Replace the RAM-007 limit of 32 with a limit of **16 active sessions** in the single shared in-memory registry. Enforce admission and insertion atomically under the registry lock.
- Expire a session at **30 minutes of inactivity** by default. Record activity at successful creation and refresh it on each successful registry lookup. Requests for unknown, deleted, or expired IDs do not refresh another session. Polling and keep-alive requests from the browser are unnecessary.
- Use a monotonic clock and an injectable .NET `TimeProvider` for deterministic tests. Prune expired records under the same registry lock before create, lookup and delete. The scan and retained registry are bounded by 16 entries. During idle periods there is no background job. An expired session cannot be acquired on the next registry operation, and expired entries do not occupy admission slots.
- Expiration and explicit deletion remove the registry entry. Calls that already obtained a reference may finish with the existing per-simulation synchronization. Neither removal nor completion of those calls re-registers the service.

## Browser capacity changes

1. Add an accessible capacity selector with the four supported options. Reflect the active value from the validated backend snapshot. Treat selecting the current active capacity as a no-op.
2. Serialize replacement with allocation, free, strategy changes and reset. When the last valid snapshot shows active allocations, ask for confirmation before creating a replacement. Cancellation leaves the existing state and selection intact.
3. Create a new session without deleting the current one. Validate its response, including that the capacity matches the requested value, before replacing the displayed state. If creation fails, retain the old session, grid, inspector and editor text, restore the selector, and log the failure. At the 16-session limit, report the conflict and retain the original session.
4. After a valid replacement takes over, call DELETE for the old ID. If cleanup fails, keep the new session active, log the cleanup failure, and let inactivity expiration reclaim the abandoned session. If a creation response includes a valid ID but an invalid snapshot, attempt cleanup of that candidate without disturbing the current session.
5. Preserve the code textarea across replacement and reset. Retain the inspected address when valid. If it is outside the new memory range, clear the inspector and obsolete selection and leave one grid cell focusable for keyboard re-entry.
6. If a mutation discovers that the current session expired, show and log the error while preserving the last displayed snapshot. Disable mutations for the expired session and offer a fresh start at the selected capacity, including the previously active value.

## Grid and accessibility

- Derive the square side from the validated backend capacity. Render exactly one cell per byte. Validate the decoded byte count and region and heap ranges against the snapshot capacity. Region boundaries and allocation placement come from the backend.
- Rebuild on initialization or when the grid dimensions change. Keep existing cells during ordinary mutations and update only changed visual or accessible cell state. Apply grid sizing through stylesheet rules and supported-size classes compatible with CSP.
- Derive ARIA counts, keyboard movement, address validation and inspector bounds from the current grid. Keep fixed geometry for a given capacity across viewport sizes. Log successful capacity changes and failures with the existing bounded diagnostic console.

## Proposed additive public contracts

Approve these definitions before implementation. Preserve `ISimulationSessionManager`, `IMemorySimulationService`, all Domain contracts and all existing response shapes.

**Application — `src/Ramify.Application/Interfaces/IConfigurableSimulationSessionManager.cs`**

```csharp
#nullable enable

namespace Ramify.Application.Interfaces;

public interface IConfigurableSimulationSessionManager : ISimulationSessionManager
{
    Guid? Create(int capacity);
}
```

`Create(int capacity)` throws `ArgumentOutOfRangeException` for unsupported values and returns null when the registry is full. Its inherited parameterless `Create()` retains the 4096-byte default. Both interface registrations resolve the same singleton registry.

**Presentation — `src/Ramify.UI/Models/Requests/CreateSimulationRequest.cs`**

```csharp
#nullable enable

namespace Ramify.UI.Models.Requests;

public sealed record CreateSimulationRequest(int? Capacity = null);
```

Add `public MemorySimulationService(int capacity)` while retaining the existing parameterless constructor. The new overload uses the supported configuration set and throws `ArgumentOutOfRangeException` for an unsupported capacity. Use an internal clock-injection constructor on the session manager for deterministic tests, with the existing public parameterless constructor using `TimeProvider.System`.

## Acceptance and verification

1. Application tests cover the complete region partition and heap invariants at every supported capacity, the default constructor, rejection of unsupported capacities, and independent sessions at different capacities. Existing allocation, release, strategy, reset and identity tests continue to pass.
2. Registry tests use a controlled clock to cover refresh before the threshold, expiry exactly at the threshold, reclamation on create, and concurrent admission and lookup. Exercise the 16-session ceiling, an expired session held by an in-flight operation, and slot recovery by deletion and expiry.
3. HTTP tests cover legacy creation with no body, supported capacities, rejection of invalid inputs even at the limit, isolating differently sized sessions, and the existing Location, serialization, status, no-cache and error contracts.
4. Browser checks cover all four cell counts and keyboard dimensions, confirmation and cancellation, state preservation when replacement fails at the limit, successful replacement and cleanup, inspector revalidation, code preservation, and recovery after expiry. Verify responsive layout and report manual checks.
5. Run the solution build and all test suites. Complete separate backend and frontend security audits with findings and retest evidence.

## Out of scope

Arbitrary sizes, in-place resizing, persistence, authentication, distributed session management, and changes to the interpreter or allocation strategies.
