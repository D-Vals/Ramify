# Ramify — System Constitution

## 1. Technology

- Target .NET 10 and C# 12.
- Follow Clean Architecture: Domain, Application, Infrastructure, UI.
- Use ASP.NET Core, EF Core Code-First, SQLite and parameterized LINQ.
- Use semantic HTML5, CSS Custom Properties and Vanilla ES6+ JavaScript.
- No external frontend frameworks.

## 2. Architectural Authority

- The lead developer owns architectural decisions, public contracts and domain invariants.
- Implement only explicitly assigned tasks against committed specifications.
- Never modify public interfaces under `src/Ramify.Application/Interfaces/`.
- Never modify developer-defined domain contracts without human intervention.
- Never bypass project dependency boundaries.
- Never introduce speculative abstractions or unrelated changes.
- Stop when requirements or contracts are ambiguous.

## 3. Backend Standards

- Keep method bodies under 30 lines.
- Enable nullable reference types and perform explicit nullability checks.
- Use `#nullable enable` in handwritten C# source files.
- Follow SOLID principles without unnecessary abstraction.
- Keep controllers thin and domain logic independent of infrastructure.
- Use EF Core parameterized LINQ exclusively for database queries.
- Never construct dynamic SQL.
- Never expose stack traces or internal exception details to clients.
- Use ASP.NET Core Identity or BCrypt if password authentication is implemented.
- Never execute arbitrary user-submitted programs on the host system.
- Enforce simulation resource limits and server-side validation.

## 4. Frontend Standards

- Preserve developer-authored semantic HTML skeletons and design tokens.
- Use semantic elements and native interactive controls.
- Consume `:root` design tokens defined in `style.css`.
- Use modular CSS, Grid and Flexbox.
- Never generate inline styles.
- Use ES6+ strict mode, event delegation and Fetch API.
- Never use `eval()`, `innerHTML` or other unsafe DOM injection sinks.
- Insert dynamic text through `textContent`.
- Use safe DOM node creation.
- Preserve WCAG 2.1 AA accessibility and appropriate ARIA semantics.
- Enforce a strict Content Security Policy.
- Never store sensitive data in insecure client-side storage.

## 5. Dependency Governance

- Never add or update dependencies without explicit approval.
- Propose new dependencies through a [DEPENDENCY RFC].
- Document necessity, alternatives, maintenance, security and performance.
- Verify NuGet vulnerability information before approval.
- For frontend libraries, evaluate bundle weight and accessible fallbacks.
- Never change target frameworks or language versions without approval.

## 6. Agent Execution

- Inspect only files relevant to the assigned task.
- Follow committed specifications and existing contracts.
- Do not expand task scope.
- Add or update relevant tests.
- Run appropriate verification commands.
- Do not conceal failures or weaken tests to obtain passing results.
- Do not commit, push or perform destructive operations without approval.
- Return unified Git diffs only for implementation tasks.
- Request clarification or dependency approval before implementation when required.

## 7. Security Verification

Before submission, conduct separate AI-assisted backend and frontend security audits.

Backend audit scope:
- SQL injection.
- Broken access control.
- Stack trace leakage.

Frontend audit scope:
- DOM script injection.
- Form validation bypasses.
- Insecure client-side data exposure.

Document findings, severity, remediation and retest evidence.

## 8. Definition of Done

Changes must satisfy the approved specification, preserve architectural boundaries, pass relevant tests and undergo human review before being committed.