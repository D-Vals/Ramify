# RAM-010 — C-like interpreter foundation

- **Status** — Architecture approved. Amended specification and contract definitions approved.
- **Layers** — Domain, Application and Presentation
- **Dependencies** — ADR-001, RAM-005 through RAM-009, WEB-002

## Execution model

Use a tokenizer, parser, semantic validator and iterative execution engine with separate responsibilities. The tokenizer emits source spans. The parser consumes the complete token stream through end of input. Validate names, types, operators and built-in usage across the complete program before any simulator mutation or output. Runtime validation handles values, available space, initialization, provenance and access. Execution is deterministic for the same source, memory configuration and allocation strategy.

The interpreter executes only the statement forms below. There is one program scope and one downward-growing stack. The frontend invokes backend execution through the existing same-origin API. User source is never passed to host execution, reflection-based dispatch, dynamic compilation, or a native toolchain. No arbitrary file, network, process, environmental, or clock access is available to interpreted programs.

## Grammar

Quoted words and punctuation are literal tokens. Braces denote repetition, brackets in the grammar denote optional groups, and the quoted brackets in `postfix` are actual indexing syntax.

```text
program      = { statement } EOF
statement    = declaration ";" | assignment ";"
             | "free" "(" expression ")" ";"
             | "print" "(" expression ")" ";"
declaration  = scalar-type [ "*" ] identifier [ "=" initializer ]
assignment   = unary "=" initializer
initializer  = expression | "malloc" "(" expression ")"
scalar-type  = "int" | "char"
expression   = additive
additive     = product { ("+" | "-") product }
product      = unary { ("*" | "/" | "%") unary }
unary        = ("+" | "-" | "&" | "*") unary | postfix
postfix      = primary { "[" expression "]" }
primary      = decimal | "NULL" | identifier | "(" expression ")"
identifier   = ASCII letter or "_" followed by ASCII letters, digits or "_"
decimal      = one or more ASCII digits
```

- Whitespace separates tokens. Support `//` to newline or end of input and non-nesting `/* ... */`. Unterminated block comments are syntax errors. Comment contents never execute. Keywords and built-in names are case-sensitive and reserved.
- Indexing binds before unary operators, followed by multiplicative and then additive operators. Binary operators associate left to right. Unary operators group right to left. Evaluate operands and subscripts left to right. For ordinary assignment, resolve the target first, evaluate the right-hand side, then perform the checked store.
- A declaration introduces one scalar or a one-level pointer to a scalar. Reject redeclarations, forward references and references to a name within its own initializer. Assignment targets are named variables or scalar lvalues produced through dereference or indexing, optionally parenthesized. Address-of accepts scalar lvalues, including indexed locations, and does not read their bytes. Reject address-of a pointer variable, function calls outside the named built-ins, and implicit pointer/integer conversions.
- `&x` returns the reference to a live scalar slot even when `x` is uninitialized. For `&*p`, evaluate `p`, then validate the full scalar lvalue using RAM-009's address checks. Null faults with `NULL_DEREFERENCE`, and a stale pointer reports its lifetime fault. For `&p[i]`, evaluate the pointer then the index, apply the checked scaled offset, and validate the resulting scalar lvalue. Null in the offset step faults with `NULL_POINTER_ARITHMETIC`. A one-past pointer can be moved back into the original object by a valid offset, but `&*p` or `&p[i]` faults when the resulting lvalue is still one past the object. These operators preserve the resolved provenance. Only reads needed to evaluate the pointer or index expressions require initialization and emit read events. The target bytes need not be initialized.
- Scalar arithmetic promotes `char` to signed 32-bit `int`. Check every `int` arithmetic operation, including unary negation. Division truncates toward zero and remainder has the dividend's sign. Divide or modulo by zero yields `DIVIDE_BY_ZERO`. The out-of-range `Int32.MinValue / -1` and corresponding remainder operation yield `INTEGER_OVERFLOW`, as do other unrepresentable results. Decimal literals must be in 0–2147483647, except the magnitude 2147483648 is accepted as the direct operand of unary minus. Other out-of-range literals are rejected before execution. Scalar writes to `char` require 0–255 and report `INTEGER_OVERFLOW` otherwise.
- `NULL` and the integer literal zero in a pointer assignment or initialization produce a null of the destination type. `free(NULL)` and `free(0)` are no-ops. Other expressions can use null through a typed variable. Match pointer assignments by pointee type. Pointer arithmetic allows `p + i`, `i + p` and `p - i`, with an integer offset scaled by the target size, and uses RAM-009 bounds and provenance. Widen offsets before negation or scaling so subtraction of `Int32.MinValue` cannot wrap. Reject pointer differences, comparisons and other pointer arithmetic. `p[i]` is equivalent to `*(p + i)`.
- A scalar or pointer declaration reserves aligned Stack storage. With no initializer, the slot is logically uninitialized. Reading an uninitialized variable faults. Heap bytes also start logically uninitialized. The physical buffer, including retained bytes, follows RAM-009. Symbols and stack objects remain inspectable until a successful load or Reset. No implicit releases occur at completion, on Stop, or after a fault.
- `malloc(size)` is valid only as a complete initializer for a pointer variable or the right-hand side of assignment to a named pointer variable. It allocates the requested positive number of bytes through the existing strategy and returns a pointer with the destination element type. For insufficient contiguous space, store typed null and emit a `HEAP_EXHAUSTED` warning. A zero or negative size faults with `INVALID_ALLOCATION_SIZE`. Neither outcome performs an implicit byte write to the Heap. `free(pointer)` follows RAM-009, including detection of double free. It does not clear the pointer variable or physical bytes.
- `print(expression)` writes one line of invariant decimal text for a scalar or `0x` followed by uppercase hexadecimal digits for an initialized pointer, including null. It does not dereference a pointer. Source code cannot define or override built-ins.

The editor can use this program at every supported capacity:

```c
int *numbers = malloc(16);
numbers[0] = 42;
numbers[1] = 25;
print(numbers[0] + numbers[1]);
free(numbers);
```

The example requests 16 Heap bytes and reserves one 8-byte aligned pointer slot. The first two elements occupy eight bytes, and all four initial Heap starts satisfy `Int32` alignment. Addresses below are decimal and endpoints are exclusive.

| Capacity | Heap region | Example allocation | Pointer slot |
| ---: | --- | --- | --- |
| 64 | [16, 48) | [16, 32) | [56, 64) |
| 256 | [64, 192) | [64, 80) | [248, 256) |
| 1024 | [256, 768) | [256, 272) | [1016, 1024) |
| 4096 | [1024, 3072) | [1024, 1040) | [4088, 4096) |

The example prints `67` and leaves no live Heap allocations. The released block retains `2A 00 00 00 19 00 00 00` in its first eight bytes. The stack variable still holds a stale pointer to the released allocation.

## Statement outcome and diagnostics

Expected runtime faults stop execution at the first fault. Prior successful statements remain committed. A faulting statement makes no changes to physical bytes, initialization or provenance, the Stack cursor, symbol or Heap metadata, identity counters, or printed output. The attempt may update execution status, the fault position, and diagnostics. It does not advance the execution cursor or increase the count of completed statements. Successful reads performed while evaluating a later fault may appear in the trace. Emit write, allocation and release events only for committed effects.

Under the existing session lock, validate the statement's fallible work before committing its side effects:

- **Declaration** — Compute and validate a candidate Stack slot without reserving it or consuming its identity. Evaluate the initializer and check the destination type and value. Commit the slot, symbol and optional store only after validation. A failing initializer leaves no visible declaration or slot.
- **Ordinary assignment** — Resolve and validate the full target, evaluate the right-hand side, then check the value before the store. Evaluation can read memory and produce local values. It cannot write, allocate or release memory.
- **Declaration or assignment with `malloc`** — Preflight the Stack slot and symbol for a declaration, or validate the existing named pointer slot for assignment. Evaluate and validate the size and destination type before calling the Heap allocator. Once allocation begins, the remaining commit must contain only prevalidated operations: install the declaration if present and write the returned pointer, or write typed null with `HEAP_EXHAUSTED` on a no-fit result. Heap exhaustion is a completed statement with a warning and consumes no Heap ID. A failing size expression, invalid size, or invalid destination must leave the old pointer or undeclared name, Heap and Stack exactly as they were. Pointer assignment never implicitly frees the old target.
- **Release and print** — Validate the pointer and allocation identity before release. Evaluate and format the expression and check both output limits before appending a print line.

Use local candidates and prevalidated commits. Full simulation copies, general transactions and rollback of arbitrary writes are outside this milestone. Unexpected host failures still use the existing sanitized-error and reconciliation path.

Use stable uppercase diagnostic codes with severity, sanitized text and a source span. Report syntax errors, semantic errors, resource limits, arithmetic faults and RAM-009 faults through structured data. Use `INVALID_SYNTAX`, `UNSUPPORTED_SYNTAX`, `INVALID_LITERAL`, `DUPLICATE_SYMBOL`, `UNKNOWN_SYMBOL`, and `TYPE_MISMATCH` for pre-execution errors. Point at the narrowest available offending token or expression. Spans use zero-based UTF-16 offsets and lengths, and one-based lines and columns. Interpret CRLF as one line break, and point end-of-input errors at a zero-length span after the last character.

Emit bounded, range-based events for reads, writes, allocations, releases and memory faults. The most recent execution action exposes its event list and a truncation flag. Diagnostic and event ordering follows statement evaluation order. Use visible text for fault severity and meaning.

## Program lifecycle and controls

| Action | Proposed behavior |
| --- | --- |
| Load | Parse and validate the whole source. If accepted, reset physical bytes and Heap and Stack metadata, retain the selected strategy, capacity and Heap ID progression, then enter `Ready` with a new server-generated execution ID. Rejected source preserves the current simulation and execution. |
| Run | Continue the loaded source until completion, Stop, a fault, or an execution limit. Implement Run as serialized backend requests of at most 16 statements each. A nonterminal batch returns `Paused` with the next source span. There is no server-side background run. |
| Step | Execute exactly one statement in `Ready` or `Paused`, or transition directly to `Completed` for an empty program. Return the resulting memory and execution state together. |
| Stop | End further execution of the current program, retaining bytes, symbols, allocations and output. The current bounded batch may finish. Stop is idempotent for the same execution ID and preserves an already terminal state. |
| Reset | End the current execution, clear its state and output, zero memory and reset allocation metadata through the same session lock. Preserve editor text, capacity, strategy and Heap IDs. |

- The UI displays **Starting a program resets this simulation** adjacent to Run and Step. When loading a new source would discard allocations, nonzero bytes, or an existing execution, ask for confirmation before the load. The first Run or Step loads the editor text automatically. Restart after a terminal state requires a new load even for identical text. Edits to the textarea never change an already-loaded program. Stop or Reset before loading different text into an active execution.
- Run and Step requests include the execution ID so a delayed command cannot advance a replacement program. Use the existing per-session lock to coordinate mutations, current execution state, and the combined snapshot. Reject manual allocation, release, strategy changes, and replacement Load while an execution is `Ready` or `Paused` with HTTP 409 and `EXECUTION_ACTIVE`. Reset remains available as explicit cancellation and clearing. Retrieval and inspection remain available.
- Keep the existing browser mutation serialization and tagged-request replay protection. On a lost or malformed mutation response, stop scheduling Run quanta and reconcile with execution GET before enabling further mutations. If GET fails, show a refresh action and keep writes disabled. Never automatically resend the uncertain command. A user who presses Stop during a Run quantum immediately prevents further scheduling; submit Stop once the in-flight response or GET reconciliation establishes the current ID.
- Highlight the next or faulting span when it refers to the text currently in the editor. Use an accessible line and column indicator when textarea highlighting is impractical or the editor has changed. Render variables, output, and diagnostics with text-only DOM APIs. Report uninitialized values or stale pointers through metadata without reading their target memory.
- Display access events on a transient overlay layer using existing read, write, success, warning and violation tokens. Apply overlays only after validating the event range against the current snapshot. Before indexing cells, require an unsigned decimal address that can be converted losslessly to an in-range index, a positive integer length, and `length <= capacity - address`. Missing, invalid or out-of-bounds ranges remain diagnostic text without drawing or clipping an overlay onto another cell. Replace prior overlays on each new execution-action snapshot, and clear them on Reset and session replacement. Keep byte text legible and region colors intact. Editor and highlight state remain page-local. Only explicit loading submits source. Do not log raw source server-side or store it in the browser.

## Request replay protection

- Extend the existing UI-layer replay filter to cover all tagged simulation mutations, including creation, deletion, manual mutations, Reset and the new Load, Run, Step and Stop routes. The browser sends a fresh nonempty GUID in D format in one `X-Ramify-Request-Id` header per user command or Run quantum. Existing untagged callers keep their current behavior without replay protection. GET is unaffected. Reject invalid tag syntax with HTTP 400 and `INVALID_REQUEST`.
- After structural request validation, claim a tag atomically and bind it to a fixed-size command fingerprint. Include the HTTP method, route operation, any validated session and execution IDs, and the effective bound request properties. Use a canonical representation with distinct field boundaries and hash the exact source content when Load has a source. Ignore unknown JSON properties and insignificant JSON formatting. Keep the original source, request body and response out of the replay registry and logs.
- For an identical tag and command, run only the first request. A duplicate waits for the first action to finish if it is in flight, then returns HTTP 409 and `MUTATION_OUTCOME_UNKNOWN` without returning a cached response or rerunning the action. Cancellation of the duplicate's wait must not cancel the first action.
- For the same tag with a different command, target or effective payload, immediately return HTTP 409 and `REQUEST_TAG_CONFLICT`. Do not execute the conflicting command or disclose the original command or result. The browser must reconcile the known session through GET on either response, without resending the tagged write.
- Keep at most 1024 entries per server process, shared across sessions, including in-flight entries and completed fingerprints. Evict the oldest completed entry first when space is needed. Never evict in-flight entries. If all entries are in flight, return HTTP 409 and `MUTATION_OUTCOME_UNKNOWN` before executing a new tagged request. Protection ends when an entry is evicted or the process restarts. If creation's result is uncertain and no session ID is known, retain any previous session and let inactivity expiration reclaim an abandoned session.

## Proposed execution and HTTP contracts

The following complete additive definitions are for the developer to author and commit at the indicated paths. Preserve `IMemorySimulationService`, session manager contracts and RAM-006 snapshots. After the commit, the agent implements the internal tokenizer, parser, validator, execution engine, replay filter changes, session wiring, HTTP actions and UI behavior. The new interface uses the existing session service with one registry and one physical buffer per session.

### `src/Ramify.Application/Models/Execution/ExecutionSnapshot.cs`

```csharp
#nullable enable

using System;
using System.Collections.Generic;
using Ramify.Application.Models.Simulation;

namespace Ramify.Application.Models.Execution;

public enum ExecutionStatus { Idle, Ready, Paused, Completed, Faulted, Stopped, LimitReached }
public enum ExecutionSeverity { Info, Warning, Error }
public enum MemoryEventKind { Read, Write, Allocate, Release, Fault }

public sealed record SourceSpan(int Offset, int Length, int Line, int Column);
public sealed record ExecutionDiagnostic(string Code, ExecutionSeverity Severity,
    string Message, SourceSpan? Span, string? Address, int? Length);
public sealed record MemoryEventSnapshot(MemoryEventKind Kind, string? Address,
    int? Length, string? AllocationId, SourceSpan? Span);
public sealed record VariableSnapshot(string Name, string Type, string Address,
    string? Value, bool IsInitialized, string? PointerState);
public sealed record ExecutionSnapshot(Guid? ExecutionId, ExecutionStatus Status,
    int StatementsExecuted, SourceSpan? CurrentStatement, SourceSpan? NextStatement,
    SimulationSnapshot Memory, IReadOnlyList<VariableSnapshot> Variables,
    IReadOnlyList<string> Output, IReadOnlyList<ExecutionDiagnostic> Diagnostics,
    IReadOnlyList<MemoryEventSnapshot> Events, bool EventsTruncated);
public sealed record ProgramLoadResult(bool Accepted, ExecutionSnapshot Snapshot,
    IReadOnlyList<ExecutionDiagnostic> Diagnostics);
```

### `src/Ramify.Application/Interfaces/ISimulationExecutionService.cs`

```csharp
#nullable enable

using System;
using Ramify.Application.Models.Execution;

namespace Ramify.Application.Interfaces;

public interface ISimulationExecutionService : IMemorySimulationService
{
    ExecutionSnapshot GetExecution();
    ProgramLoadResult Load(string source);
    ExecutionSnapshot RunBatch(Guid executionId);
    ExecutionSnapshot Step(Guid executionId);
    ExecutionSnapshot Stop(Guid executionId);
}
```

### `src/Ramify.Application/Models/Execution/SimulationExecutionConflictException.cs`

```csharp
#nullable enable

using System;

namespace Ramify.Application.Models.Execution;

public sealed class SimulationExecutionConflictException : Exception
{
    public const string ExecutionActive = "EXECUTION_ACTIVE";
    public const string ExecutionNotCurrent = "EXECUTION_NOT_CURRENT";
    public const string ExecutionNotRunnable = "EXECUTION_NOT_RUNNABLE";

    public SimulationExecutionConflictException(string code)
        : base("The command conflicts with the current simulation execution state.")
    {
        Code = code switch
        {
            ExecutionActive or ExecutionNotCurrent or ExecutionNotRunnable => code,
            _ => throw new ArgumentOutOfRangeException(nameof(code))
        };
    }

    public string Code { get; }
}
```

### `src/Ramify.UI/Models/Requests/LoadProgramRequest.cs`

```csharp
#nullable enable
namespace Ramify.UI.Models.Requests;

public sealed record LoadProgramRequest(string Source);
```

- Execution collections and buffer snapshots are independent. `StatementsExecuted` counts successfully completed statements. A fault appears in `CurrentStatement`. `NextStatement` is null when there is no subsequent command to execute. `VariableSnapshot.Value` is null when uninitialized, and otherwise uses invariant decimal text for scalars and hexadecimal display text for pointers. `PointerState` is null for scalars and uninitialized slots, and one of `NULL`, `LIVE` or `STALE` for initialized pointers. This display metadata conveys no access authority.
- Execution addresses and allocation IDs are invariant decimal strings for transport. The existing memory snapshot still uses its current address fields and Base64 physical buffer. Execution statuses, event kinds and severities serialize as the listed enum names for the new endpoints only. Stable diagnostic codes are strings.

| Method | Proposed route | Result |
| --- | --- | --- |
| GET | `/api/simulations/{id}/execution` | Current `ExecutionSnapshot`, including `Idle` after Reset |
| POST | `/api/simulations/{id}/execution/load` | `ProgramLoadResult` with snapshot and validation diagnostics |
| POST | `/api/simulations/{id}/execution/{executionId}/run` | `ExecutionSnapshot` after a bounded quantum |
| POST | `/api/simulations/{id}/execution/{executionId}/step` | `ExecutionSnapshot` after one statement or terminal transition |
| POST | `/api/simulations/{id}/execution/{executionId}/stop` | `ExecutionSnapshot` after Stop |

Valid requests return HTTP 200 even when the program is rejected, faults, or reaches an execution limit. HTTP 400 is for missing, malformed or structurally invalid requests, HTTP 413 is for requests over the transport cap, and HTTP 404 keeps the existing unknown-session behavior. Return HTTP 409 with `EXECUTION_NOT_CURRENT` for a mismatched execution ID, `EXECUTION_NOT_RUNNABLE` for Run or Step on a terminal state, and `EXECUTION_ACTIVE` for a conflicting manual mutation or Load. Preserve existing no-cache and sanitized-error behavior. The established Reset route and response shape remain. Execution GET returns Idle after Reset.

Application guards use `SimulationExecutionConflictException` for conflicts on actions whose existing result type has no failure field. The controller maps that exception to a sanitized HTTP 409. For existing manual allocation and release calls, use an unsuccessful `SimulationOperationResult` with `EXECUTION_ACTIVE` and the unchanged memory snapshot to preserve those response shapes. Apply both guards within the existing session lock.

## Proposed limits

Enforce limits on the server. Bound allocation and work before consuming a larger buffer, recursion depth, or growing collections. A browser-side character limit can supplement server validation.

| Resource | Limit and behavior |
| --- | --- |
| Load request body | 64 KiB, HTTP 413 over the wire limit |
| Source and identifiers | 8192 UTF-16 code units and 32 ASCII characters per identifier |
| Tokens and nesting | 2048 non-EOF tokens and 32 levels of parser and AST depth, including long unary and binary chains |
| Parsed program | 128 statements and 64 symbol declarations |
| Execution | 96 statement attempts per loaded program, shared by Run and Step. At most 16 attempts per Run request. Refuse the next statement at the limit, report `STEP_LIMIT`, and transition to `LimitReached`. Exact-limit completion succeeds. |
| Printed output | 64 lines and 2048 UTF-8 bytes including line separators. An exceeding print emits `OUTPUT_LIMIT` before appending and stops execution. |
| Diagnostic and event retention | At most 16 validation diagnostics per rejected load, 16 retained runtime diagnostics per execution, and 64 retained events per action. Preserve space for a terminal fault or limit diagnostic and mark truncated event output. |
| Memory and session lifetime | At most the session's existing physical capacity, up to 4096 bytes, with bounded metadata proportional to capacity and the program limits. Keep one loaded program and one execution state per session. Preserve 16 registry entries and inactivity expiration. |

Parser and validator limits reject the complete load with `SOURCE_LIMIT`, `TOKEN_LIMIT`, `NESTING_LIMIT`, `STATEMENT_LIMIT`, or `SYMBOL_LIMIT`. Programmatic allocation and stack limits use RAM-009 diagnostics. Resource rejection must keep the service responsive and release the session lock.

## Acceptance and verification

1. Domain tests cover tokenization, both comment forms, precedence and associativity, source spans, full-program validation, invalid syntax and unsupported constructs, signed literals and arithmetic, invalid division and overflow, pointer scaling and indexing, initialization and provenance, null, boundary and alignment faults, use-after-free and double free, stack exhaustion and heap exhaustion. A syntax or semantic error after a valid initial statement must produce no execution effects.
2. Application tests compare Run and repeated Step for the same source. Verify control states, Stop at a batch boundary, reset and strategy preservation, every resource limit and its boundary, execution IDs, snapshots, output and event bounds, byte retention and reuse, and concurrent controls and manual mutations in isolated sessions. Compare bytes, symbols, cursor and identities before and after a failing declaration initializer, exhausted declaration slot, and failed `malloc` size in both a declaration and an assignment. Verify that valid heap exhaustion commits only the null destination and warning.
3. HTTP tests cover status and shape for each route, invalid bodies, oversized source and body, stale IDs, concurrent actions, and GET recovery after an uncertain write. Exercise in-flight and completed duplicates, conflicting payload, operation and target tags, completed-entry eviction, and saturation with entries in flight. Verify cross-session isolation, existing expiration and 16-session admission, no-cache, loopback and Origin restrictions, sanitized failures and source exclusion from logs. Run the solution build and all Domain, Application and integration tests.
4. Browser checks cover Run through multiple quanta, exact single-statement Step, Stop with memory retained, Reset with zeroed memory and editor preserved, refused or cancelled new loads, busy and recovery states, accessible statement location and variable values, and visible diagnostics. Verify the specified editor example at all four capacities. Exercise RAM-009 byte display and verify overlays leave region colors intact, including when an out-of-bounds fault produces diagnostic text without a cell overlay.
5. Conduct separate backend and frontend security audits. Review execution isolation, locking and replay, input and output limits, DOM injection, output escaping, and absence of sensitive source or program state in browser storage or logs. Report any remaining physical-device or screen-reader checks.

## Decisions for approval and scope

- Confirm the proposed top-level statement grammar and one-level pointers. The editor's current C example requires a grammar-valid replacement when execution is enabled. Function definitions, loops, blocks, recursion, structs, arrays declared by name, floating point, external libraries, preprocessor directives, native compilation, and permissive undefined behavior are out of scope.
- Confirm that accepted Load clears existing simulation state after the interface discloses the reset, and that heap exhaustion stores a typed null with a warning. Existing byte-granular allocation, strict uninitialized reads and protected Static memory are specified in RAM-009.
- Confirm the bounded Run quantum and cooperative Stop behavior. During an active program, manual mutations are rejected except for explicit Reset. Continue to use the same session lock and no background interpreter process.
