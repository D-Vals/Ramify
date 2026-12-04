# Ramify — System Constitution

## 1. Stack

- .NET 10 / C# 12.
- Clean Architecture: Domain, Application, Infrastructure, UI.
- ASP.NET Core, EF Core Code-First, SQLite.
- Semantic HTML5, CSS Custom Properties, Vanilla ES6+ JavaScript.
- No external frontend frameworks.

## 2. Architectural Authority

- The lead developer owns architecture, public contracts and domain invariants.
- Implement only assigned tasks against committed specifications.
- NEVER modify public interfaces in `Application/Interfaces/` or developer-defined domain contracts.
- Preserve project dependency boundaries.
- Resolve routine implementation details independently.
- Stop for ambiguities affecting contracts, architecture, security or acceptance criteria.
- No speculative abstractions, unrelated refactoring or scope expansion.

## 3. Backend

- Method bodies must contain fewer than 30 lines. Do not evade this restriction through formatting.
- Use `#nullable enable` and explicit nullability checks.
- Follow SOLID without unnecessary abstraction.
- Keep controllers thin and domain logic infrastructure-independent.
- Enforce EF Core parameterized LINQ. NO dynamic SQL.
- Never expose internal exceptions or stack traces to clients.
- Use ASP.NET Core Identity or approved BCrypt implementations if authentication is required.

## 4. Simulation Safety

- All memory addresses and processes are simulated.
- Never execute user-submitted programs directly on the host.
- Enforce memory, execution-step and output limits.
- Preserve deterministic behavior for identical inputs, configuration and initial state.
- Represent simulated faults explicitly without compromising host safety.
- Keep simulation logic independent of persistence and presentation.

## 5. Frontend

- Preserve developer-authored HTML skeletons and CSS design tokens.
- Use semantic HTML, native controls, modular CSS, Grid and Flexbox.
- Use ES6+, strict mode, event delegation where appropriate and Fetch API.
- No inline styles, `eval()`, `innerHTML` or unsafe DOM injection.
- Use `textContent` and safe DOM node creation.
- Preserve WCAG 2.1 AA accessibility and strict CSP compatibility.
- Enforce server-side validation. Never store sensitive data insecurely on the client.

## 6. Dependency Governance

- Never add or update dependencies, frameworks or language versions without approval.
- Submit a [DEPENDENCY RFC] covering necessity, alternatives, maintenance, security and performance.
- Verify dependency vulnerabilities before approval.
- Evaluate frontend bundle weight and accessibility where applicable.

## 7. Execution

- Inspect only relevant specifications, contracts, implementation and tests.
- Implement the smallest complete solution satisfying acceptance criteria.
- Add or update relevant xUnit tests.
- Run appropriate build, test and security checks.
- Never weaken tests or conceal failures.
- Never overwrite unrelated developer changes.
- Never commit, push or perform destructive operations without approval.
- Return unified Git diffs ONLY for implementation deliverables. No conversational text or filler.
- If blocked, return only the required clarification, failure report or approval request.

## 8. Security Verification

Perform targeted security checks on affected functionality.

Before final submission, conduct separate AI-assisted audits:

- Backend: SQL injection, broken access control, exception leakage and simulation isolation.
- Frontend: DOM injection, validation bypasses and sensitive data exposure.

Document findings, severity, remediation and retest evidence.

## 9. Definition of Done

- Approved specification satisfied.
- Architectural boundaries preserved.
- Relevant tests and security checks passed.
- Human review completed before committing.