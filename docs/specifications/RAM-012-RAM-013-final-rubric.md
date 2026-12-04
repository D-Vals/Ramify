# RAM-012 and RAM-013 — Final rubric batch

**Status** — aproved
## RAM-012 — Saved programs

- Persist a server-generated GUID, name, source, capacity, strategy, and UTC creation and modification times. Each record is an independent editor document. Physical bytes, active execution, allocation IDs and pointer provenance remain session state.
- Use a scoped Infrastructure EF Core repository and DbContext, with a committed Code-First initial migration and model snapshot. Use parameterized LINQ for request-driven queries and EF change tracking for writes. Startup applies the explicit migration before accepting requests. Tools and verification use a separate database. Default to a per-user local application-data directory outside `wwwroot`. Resolve and validate the configured path before opening it. Document its location, plaintext contents and backup implications. Keep EF access and connection configuration out of Application and Domain.
- Accept names of 1–80 UTF-16 code units after trimming, reject control characters, and allow duplicate names. Source may be empty, must be at most 8192 UTF-16 code units, and is stored verbatim. Saving does not load or validate interpreter grammar. Require a strict JSON integer capacity (64, 256, 1024, 4096) and strategy (0 for First Fit, 1 for Best Fit). Reject missing, null and invalid fields. Cap create/update request bodies at 64 KiB.
- Cap the database at 128 live records with no historical versions. Enforce count and insertion in one SQLite write transaction, including concurrent requests with separate DbContexts. A failed admission changes no records. Update replaces editable fields, keeps the ID and creation time, and records a UTC modification time no earlier than the prior one. Committed updates use last-write-wins. Lists omit source and are ordered by modification time descending, then GUID ascending. Source and row caps bound retained content. SQLite file size may reflect prior pages and journal overhead.

| Method | Route | Success |
| --- | --- | --- |
| POST | `/api/saved-programs` | 201 with the saved record and a Location header |
| GET | `/api/saved-programs` | 200 with summaries |
| GET | `/api/saved-programs/{id}` | 200 with the saved record and source |
| PUT | `/api/saved-programs/{id}` | 200 with the updated record |
| DELETE | `/api/saved-programs/{id}` | 204 |

Use GUIDs in D format, ISO 8601 UTC timestamps, camel-case JSON, and the existing `errorCode` envelope. Use 400 `INVALID_REQUEST` for malformed request data or IDs, 404 `SAVED_PROGRAM_NOT_FOUND` for a valid missing ID, 409 `SAVED_PROGRAM_LIMIT_REACHED` for a full store, 413 `REQUEST_TOO_LARGE` for oversized bodies, and sanitized 500 `INTERNAL_ERROR` for unexpected failures. Use 503 `SAVED_PROGRAM_STORE_UNAVAILABLE` for recognized transient storage failures.

Apply no-store caching and existing loopback, Host and same-origin protections to every saved-program route. Preserve simulation replay behavior. Cover tagged saved-program writes with the existing bounded replay policy and include operation, ID and validated effective fields in the fingerprint. Retain only the fingerprint and completion metadata. After uncertain writes, refresh server state before accepting further writes. Never automatically repeat a mutation. If a create response is lost and there is no known ID, refresh the list and let the user select the record.

Use a labeled native list and form for Save As, Open, Update and Delete. Confirm before replacing edited source or deleting a record. Opening copies source and saved settings into the editor and saved-program form only. It leaves the active memory, controls, capacity, strategy and loaded execution intact. Display the saved settings so the user can explicitly apply them through existing simulation controls. Keep source, metadata and request tags out of browser persistence and routine logs. Treat saved names and source as plain text.

## RAM-013 — Compliance and verification

- Document GoF Strategy using the heap allocation strategies. Document GoF Chain of Responsibility using Ramify's registered middleware stack, including the local-access handler's choice to reject or delegate and the outer exception handler's response handling. Document the EF repository separately as an architectural Repository pattern. Review SOLID and project dependencies. If the instructor excludes framework-composed middleware, obtain approval before proposing replacement implementation.
- Audit production methods for fewer than 30 body lines, explicit nullable handling, public surface, protected signatures, layer boundaries, SQL construction and exception leakage. Make focused corrections and preserve interpreter behavior. Retain .NET 10 and C# 12, and mark the rubric's .NET 8 deviation as requiring instructor approval.
- Check semantics, labeling, focus, keyboard interaction, dialogs, status, contrast, reduced motion, responsive geometry, static module and Fetch usage, safe DOM rendering, and aligned CSP policy in the document and HTTP header. Keep existing frontend tokens and visual identity.
- Use repository-layer and HTTP integration tests for CRUD, validation, atomic concurrent quota, timestamps, restart persistence with a temporary database, migration idempotence, and no simulation side effects. Run the complete build and test suites and interpreter regressions. Verify browser flows and responsive layouts at mobile, tablet and desktop widths. Record physical-device and screen-reader checks honestly.
- Conduct separate backend and frontend security reviews with recorded test inputs, expected and actual behavior, severity, remediation and retest evidence. Verify that punctuation and markup-like data round-trip as text, malicious origins are rejected, malformed and oversized data fail safely, storage and interpreter limits hold, replay remains bounded, and sessions remain isolated. Verify sanitized errors, safe rendering, server-side validation, no-store headers, CSP, and recovery from malformed responses. Document that local users who can reach the process share its library. Ramify has no accounts or passwords, so password hashing is inapplicable. Keep source and session data off network interfaces.
- Deliver `STATE.md`, a concise `CLAUDE.md` and/or `GEMINI.md`, scoped `AGENTS.md` updates if needed, `README.md`, security reports, `docs/design-patterns.md`, `docs/accessibility.md` and `docs/rubric-compliance.md`. Map each rubric item to code, tests or evidence using satisfied, partial, pending or instructor approval status.

## Decisions for approval

Approve the additive contracts, storage and API limits, last-write-wins updates, local shared library and editor-only Open behavior. Approve the dependency RFC before restoring packages. Confirm whether the rubric accepts Ramify's middleware chain as the second GoF pattern and obtain instructor approval for .NET 10.
