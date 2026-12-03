# RAM-007 — Simulation REST API

**Status:** Approved  
**Layer:** Application / Presentation  
**Dependencies:** RAM-001 through RAM-006

## Objective

Expose the memory simulation engine through a lightweight HTTP API suitable for an interactive educational web application, while preserving independent simulation state and architectural boundaries.

## Components

- ISimulationSessionManager
- SimulationSessionManager
- SimulationsController
- GlobalExceptionMiddleware
- HTTP request and response models

## Architectural Requirements

- Register the session manager as a singleton.
- Maintain independent MemorySimulationService instances in memory.
- Generate simulation identities on the server.
- Preserve simulation state across HTTP requests.
- Synchronize session registry operations.
- Preserve existing per-simulation synchronization.
- Keep controllers independent of Domain implementations.
- Do not modify existing simulation contracts.
- Restrict the unauthenticated prototype to local access.
- Limit the number of active simulations to 32.

## HTTP Endpoints

| Method | Route | Responsibility |
|---|---|---|
| POST | /api/simulations | Create simulation |
| GET | /api/simulations/{id} | Retrieve snapshot |
| POST | /api/simulations/{id}/allocate | Allocate memory |
| POST | /api/simulations/{id}/free | Release allocation |
| POST | /api/simulations/{id}/reset | Reset simulation |
| PUT | /api/simulations/{id}/strategy | Change strategy |
| DELETE | /api/simulations/{id} | Remove simulation |

## Functional Requirements

1. Each newly created simulation uses the RAM-006 defaults.
2. Simulation identities are unique GUIDs.
3. Operations affect only the identified simulation.
4. Unknown simulation identities must not implicitly create simulations.
5. Successful mutations return updated snapshots.
6. Expected allocation and deallocation failures preserve the current simulation state.
7. Deleting a simulation removes it from the session registry.
8. Invalid requests must be rejected through server-side validation.
9. Unexpected exceptions must produce sanitized error responses.
10. Simulation responses must disable HTTP caching.
11. Allocation identities must be transmitted as decimal strings.
12. Physical memory must be serialized as Base64.
13. The API must support same-origin frontend requests.

## HTTP Status Codes

- 200 OK: Successful retrieval or mutation.
- 201 Created: Simulation successfully created.
- 204 No Content: Simulation successfully deleted.
- 400 Bad Request: Invalid request data.
- 404 Not Found: Unknown simulation or allocation identity.
- 409 Conflict: Insufficient contiguous memory or simulation capacity limit reached.
- 500 Internal Server Error: Unexpected internal failure.

Expected allocation and deallocation failures must return the corresponding SimulationOperationResult, including the unchanged snapshot.

## Acceptance Criteria

- Simulation creation returns a unique identity and initial snapshot.
- Simulation state persists across requests.
- Multiple simulations remain independent.
- Allocation, deallocation, reset and strategy switching behave according to RAM-006.
- Unknown simulation identities return 404.
- Invalid request data returns 400.
- Expected operation failures return the appropriate status and error code.
- Simulation deletion prevents subsequent retrieval.
- Concurrent registry operations preserve consistency.
- The active simulation limit cannot be exceeded through concurrent creation.
- Allocation identities retain their full precision during JSON serialization.
- Physical memory is serialized as Base64.
- Unexpected exceptions do not expose internal implementation details.
- All previous Domain and Application tests pass.

## Out of Scope

- Authentication and user ownership.
- Automatic session expiration.
- Database persistence.
- Distributed session management.
- WebSockets and SignalR.
- Incremental snapshot transport.
- Interpreter functionality.
- Frontend implementation.