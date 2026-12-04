# WEB-001 — Interactive Memory Visualizer

**Status:** Approved  
**Layer:** Presentation  
**Dependencies:** RAM-001 through RAM-007

## Objective

Provide an interactive, accessible visualization of simulated memory, allowing students to understand memory regions, allocation strategies and heap fragmentation.

## Technical Constraints

- Semantic HTML5, CSS3 and Vanilla ES6+ JavaScript.
- No external libraries or frameworks.
- CSS custom properties for design tokens.
- Responsive CSS Grid and Flexbox layouts.
- Strict Content Security Policy.
- Safe DOM manipulation without innerHTML or eval.
- Same-origin Fetch API communication.
- Backend remains the authoritative simulation state.

## Functional Requirements

1. Automatically create a simulation when the application initializes.
2. Display the 4096-byte memory space as a 64 × 64 grid.
3. Represent each byte as an individual cell.
4. Distinguish Reserved, Static, Free Heap, Allocated Heap and Stack regions.
5. Allow users to allocate and release heap memory.
6. Allow switching between First Fit and Best Fit.
7. Allow resetting the simulation.
8. Display active allocations and heap statistics.
9. Provide an address inspector displaying hexadecimal address, decimal address, byte value, region and allocation information.
10. Display understandable operation errors.
11. Prevent overlapping mutation requests from producing inconsistent frontend state.
12. Provide keyboard-accessible controls and memory inspection.
13. Provide an explicit mechanism to close the active simulation.

## Efficiency Requirements

- Generate memory cells once per simulation initialization.
- Update only cells whose visual state changes.
- Decode Base64 memory into a Uint8Array.
- Use event delegation for memory cells and allocation controls.
- Avoid unnecessary HTTP requests.
- Consume snapshots returned by mutation endpoints.
- Preserve allocation identities as strings.
- Do not duplicate allocation algorithms in JavaScript.

## Acceptance Criteria

- The application loads through ASP.NET Core.
- All memory regions are correctly represented.
- Allocation and deallocation visibly update the memory grid.
- Strategy switching affects subsequent allocations.
- Fragmentation is visually observable.
- Statistics match backend snapshots.
- Memory inspection displays accurate information.
- Failed operations preserve the displayed simulation state.
- Controls remain usable on desktop and mobile.
- No unsafe DOM manipulation or CSP violations.
- All existing backend tests continue to pass.

## Console and Diagnostic Presentation

- Display simulation initialization, allocation, deallocation,
  strategy changes, resets and operation failures.
- Provide a clear-console action.
- Bound retained console messages to 200 entries.
- Render console messages using safe text-based DOM APIs.
- Preserve the separation between persistent memory states
  and transient diagnostic events.
- Keep the source editor hidden until interpreter support exists.
- Do not simulate unsupported memory violations in JavaScript.
- Preserve the developer-authored HTML structure and color tokens.

## Out of Scope

Interpreter, code editor, pointer operations, database persistence, authentication, distributed sessions and larger memory simulations.