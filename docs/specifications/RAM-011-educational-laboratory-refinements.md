# RAM-011 — Educational laboratory refinements

- **Status** — Approved
- **Depends on** — ADR-001, RAM-008 through RAM-010, WEB-002

## Memory map

- Add a labeled native byte-display selector for **ASCII** (default), **Hexadecimal**, and **Decimal**. In ASCII mode, display bytes `0x20`–`0x7E` as their characters and all other nonzero bytes as `.`. Space retains its ordinary blank glyph. Hexadecimal uses two uppercase digits and decimal uses unsigned `1`–`255`. Zero has no inline text in any mode.
- Use only physical snapshot bytes. Keep hexadecimal addresses on hover and keyboard focus. The inspector shows the actual byte in hex, decimal and ASCII form, including zero, with explicit names for NUL, space and nonprintable bytes. Keep region, allocation and address details, plus accessible cell labels even when inline text is hidden. Inspection can show retained or uninitialized bytes without authorizing a typed read.
- Keep the centered, expanded square grid, existing address order, region colors, navigation and incremental rendering. Hide text where the current representation cannot fit legibly. A mode change updates displayed text without rebuilding cells, moving focus, altering the snapshot or making requests.
- Use a subtle blue-purple tint on the existing transient release overlay, using a CSS color token. Preserve byte-text contrast and underlying region colors. Reserve red map overlays for memory faults, retain existing overlay range checks and clearing behavior, and track no release history.

## Character values and arrays

Extend the RAM-010 grammar with ASCII character literals as scalar primaries and with the forms `char name[N];`, `char name[N] = "…";`, and `char name[] = "…";`. `N` is a positive decimal integer literal in the signed 32-bit range. Quotes enclose ASCII source characters or the escapes `\\`, `\'`, `\"`, `\0`, `\n`, `\r`, and `\t`. Reject non-ASCII characters, raw control characters, invalid or unterminated literals, and numeric escapes other than `\0` (including an octal digit immediately after `\0`). A character literal decodes to exactly one byte and has Ramify type `char`. String literals are accepted as character-array initializers only.

```c
char letter = 'A';
char message[] = "Hello, World!";
char text[8] = "Ramify";
char* ptr = &message[0];
message[0] = 'h';
print(letter);
print(message);
```

- With inferred size, reserve the decoded byte count plus one for NUL. With explicit size, reject an initializer whose decoded payload is larger than `N`. An exact fit is legal in C and has no implicit terminator. When room remains, append NUL and zero-fill the rest. Explicitly sized arrays without an initializer start logically uninitialized and perform no physical writes. Embedded NUL bytes count toward the initializer length.
- Give each array one contiguous, byte-aligned Stack object with one lifetime identity. Reuse `Char8`, the existing byte initialization metadata and typed access checks. Validate the complete declaration, initializer and Stack range before committing the slot, identity, symbol or writes. A stack exhaustion fault leaves all of them unchanged. Emit a bounded range event for committed initialization. Validate the whole program before execution and retain the existing source, parser, execution and event limits.
- In expressions, an array name supplies a `char*` to its first element with the whole array as its originating object. This supports `p = message`, indexing, dereference, pointer offsets, `print` and `free` argument evaluation. `free(message)` faults with `INVALID_FREE` because the array belongs to the Stack. Indexed lvalues can be read, assigned and addressed under the existing rules. `&message` and whole-array assignment are rejected. Allow a one-past pointer to be formed and moved back, while requiring live provenance and an in-bounds full lvalue for access or address-of an element.
- Use the existing variable snapshot for arrays. Show the name, `char[N]` and the base address, with `IsInitialized` true only when all elements are initialized. Use `initialized` as the summary value when true and null otherwise. Keep `PointerState` null. Inspection emits no program reads and does not auto-print array contents.

## `print` and diagnostics

- Preserve decimal `int` output and hexadecimal `int*` output. `print(char)` displays one character and `print(char*)`, including a decayed array, reads a NUL-terminated sequence starting at the current pointer. `print(letter + 0)` shows its numeric code using existing arithmetic promotion. The character display rules and the string interpretation of `char*` intentionally supersede RAM-010's display for those two argument types.
- Read only initialized bytes of the live originating object, through the existing typed validation. Stop at the first initialized NUL. A null, stale, one-past or otherwise invalid starting pointer, or an uninitialized byte before the terminator, faults under the existing rules. Reaching the object end without NUL reports `UNTERMINATED_STRING` on the print argument, without reading the next object or drawing an out-of-range overlay. Previously validated reads may appear as events. An uninitialized zero is not a terminator.
- Append one output record on success. Render printable ASCII directly and escape other byte values as uppercase `\xHH`, including NUL for a scalar `char`. A sequence terminator is excluded from output. Keep the 64-record and 2048-byte budgets with existing separator accounting. If the formatted text exceeds the available budget, stop buffering text but finish the bounded scan. Memory and termination faults take precedence over `OUTPUT_LIMIT`. A faulting print appends no partial output and changes no simulated state.
- Use existing structured diagnostics and source spans for invalid literals, array forms and initializers, and for runtime faults. Report malformed character or string tokens as `INVALID_LITERAL`, invalid size literals as `INVALID_LITERAL`, and decoded initializers too large for the declared array as `TYPE_MISMATCH`. Oversized valid declarations that cannot fit the Stack fail at runtime with `STACK_EXHAUSTED`.

## Examples and Syntax

Place a labeled native **Examples** select beside the Code heading. Show a brief description, the expected result or teaching fault, and any recommended capacity. Selection only replaces editor source. Confirm before replacing text that differs from the last supplied template, and preserve the text and prior selection on cancellation. Selecting an example never loads or executes it, resets memory, changes capacity or strategy, or replaces the active backend program. Preserve existing editor and execution controls.

| Example | Capacity | Source and expected result |
| --- | --- | --- |
| Hello World and character encoding | Any | `char s[] = "Hello, World!"; char c = 'A'; print(s); print(c + 0);` prints the greeting and `65`. |
| Variables and pointers | Any | `int n = 7; int* p = &n; *p = *p + 1; print(n);` prints `8`. |
| Heap allocation and arrays | Any | `char s[] = "AB"; char* p = malloc(3); p[0] = s[0]; p[1] = s[1]; p[2] = '\0'; print(p); free(p);` prints `AB`. |
| Retained bytes after free | Any | `char* p = malloc(4); p[0] = 'R'; free(p); p = malloc(4);` leaves `R` inspectable after release and reuse. The new allocation remains logically uninitialized. |
| Use-after-free | Any | `int* p = malloc(4); *p = 7; free(p); print(*p);` faults with `USE_AFTER_FREE`. |
| Double free | Any | `int* p = malloc(4); free(p); free(p);` faults with `DOUBLE_FREE`. |
| Buffer overflow | Any | `int* p = malloc(4); p[1] = 1;` faults at the allocation boundary. |
| Uninitialized memory | Any | `int n; print(n);` faults with `UNINITIALIZED_READ`. |
| External fragmentation | 256 bytes | `char* a = malloc(32); char* b = malloc(32); char* c = malloc(32); free(a); free(c); a = malloc(80);` warns with `HEAP_EXHAUSTED`. The two holes have 96 free bytes in total, and the largest is 64 bytes. |
| Little-endian integers | Any | `int n = 16909060; print(n);` stores physical bytes `04 03 02 01` at the address of `n`. |

Add a **Syntax** button alongside **Guide**. Use a labeled native modal dialog with a visible close control, Escape support, and focus return to Syntax. Keep the conceptual Guide. The Syntax reference uses short runnable snippets and covers the following:

- `int`, `char`, `int*`, `char*`, supported scalar, pointer and character-array declarations and initializers, uninitialized storage, decimal and ASCII literals, contextual `NULL` and literal zero, and both comment forms.
- Operators from highest to lowest precedence: indexing, unary `+ - & *`, binary `* / %`, then binary `+ -`. Cover grouping, associativity, checked arithmetic, assignment as a statement, element-scaled pointer offsets, one-past pointers, array decay and indexed reads, writes and address formation.
- `malloc`, `free` and Ramify's `print`, including where calls are allowed, heap exhaustion and strict string reads. Explain the conventional C syntax and intentional differences such as fixed widths, character literal typing, checked operations, strict faults, top-level statements and byte-granular `malloc` without native C alignment guarantees.
- Run, Step, Stop, Reset and the existing load/reset behavior. Cover reported syntax, type, arithmetic and limit errors and the RAM-009 fault categories, including alignment, region and object bounds, null, provenance, stale pointers, use-after-free, invalid and double free, initialization, Stack exhaustion, and missing string terminators. Clarify the difference between inspecting raw bytes and reading through the program.

## Contracts, scope and verification

No additive public contract definitions are needed. Keep existing Domain and Application interfaces, DTO shapes, routes, session/replay behavior and serialized physical bytes. Use internal syntax and symbol metadata, internal Stack-range handling in typed memory, and the existing `ExecutionDiagnostic.Code` string for `UNTERMINATED_STRING`. No new `MemoryFaultCode` member is required. Exclude managed simulated strings, general or multidimensional arrays, variable-length arrays, concatenation, external libraries, and dependencies.

After approval and commit, verify with:

1. **Domain** — Test literal decoding and invalid inputs, full-program validation, inferred and explicit arrays, exact fit, empty and embedded-NUL initializers, zero fill, uninitialized elements and writes, boundaries and decay with offsets, stale/null/one-past access, invalid free, Stack exhaustion and declaration atomicity. Assert exact physical bytes and typed initialization through existing paths.
2. **Application and HTTP** — Test all print argument types, bounded string access with initialized and uninitialized neighbors, heap and stack provenance, output limits and no partial output, source spans, snapshots, Reset, byte retention and reuse, and session isolation. Verify unchanged response shapes and serialization. Exercise the example programs at their recommended capacities and all four capacities for the examples marked **Any**.
3. **Browser** — Check the four grid capacities at desktop and narrow sizes, all byte modes, zeroes and retained bytes, hexadecimal hover/focus addresses, inspector values, legibility, keyboard navigation, focus retention, transient release versus fault colors and incremental rendering. Verify example cancellation and selection during an existing execution, unchanged Run/Step/Stop/Reset behavior, editor preservation, and Syntax dialog keyboard and focus behavior.
4. **Final checks** — Run the solution build, all tests and separate backend and frontend security audits. Check bounded program input/output and isolation, unchanged access control and sanitized errors, safe DOM text handling, CSP compatibility and absence of source or program state in logs and browser storage. Record severity, remediation and retest evidence for findings.
