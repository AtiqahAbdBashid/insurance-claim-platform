# CLAUDE.md — Insurance Claims Management Platform

Instructions for AI-assisted development in this repository. This is a **2–3 hour technical assessment**. Prioritise its requirements and avoid overengineering.

## Source of truth

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) is the **approved** architecture. It covers schema, lifecycle, API contracts, events and roadmap.
- Don't deviate from it silently. If implementation needs a change, stop, explain the conflict and propose an amendment. Once the author approves it, update the document.
- Decisions are numbered D1, D2, … in §2. Cite them in code reviews and in journal entries.

## Stack

- **Backend:** C# on ASP.NET Core Web API (.NET 10 LTS), EF Core, SQLite, Swagger/OpenAPI, xUnit.
- **Frontend:** Angular + TypeScript.
- **Messaging:** Kafka through Confluent.Kafka 2.16.0, optional (D38). Dispatch is off by default (`Messaging:Provider=None`). No broker infrastructure is part of the repository.
- **SDK:** `global.json` pins .NET SDK `10.0.404`, because .NET 11 is also installed. Create it at the start of backend implementation (D20).

## Implementation order

1. **Backend first.** Follow the milestones in ARCHITECTURE.md §14, **one milestone at a time**, and stop for the author's review after each.
2. Don't build frontend features, mocks, or functionality from future milestones unless asked. Don't install dependencies without approval. The Angular CLI will be a project-local, pinned devDependency, never global (D26).
3. Don't add anything that ARCHITECTURE.md defers:
   - document uploads;
   - unprompted claimant submissions;
   - a standalone internal-notes endpoint;
   - foreign-exchange conversion;
   - a ClaimAssignments, ClaimDecisions or ClaimNumberSequences table;
   - a seventh production market;
   - a Kafka broker.

## Architecture rules

- **Modular monolith:** Identity, Claims and Reporting modules, plus SharedKernel and Infrastructure. Modules interact only through public interfaces.
- **REST** for synchronous operations, using task-based command endpoints (`/approve`, `/reject`, …), not generic status updates.
- **Asynchronous events** are written to `OutboxMessages` in the **same transaction** as the state change. When enabled, `OutboxDispatcher` publishes them through `IIntegrationEventPublisher` (Kafka) with at-least-once delivery. Never present log output or a fake publisher as real delivery, and never claim exactly-once.
- **The domain layer is transport-agnostic**: no HTTP types or status codes in `SharedKernel` or the module `Domain/` folders. The Claims module has no ASP.NET Core reference. The API layer maps domain exceptions to ProblemDetails.
- **The backend API contract is authoritative** (D28, ARCHITECTURE §8.4). Never reshape the API to fit the UI-prototype mock.
- **The claim lifecycle** is enforced only inside the `Claim` aggregate, following the transition matrix in ARCHITECTURE §7.2. Invalid transitions return 409. Only the owning claimant may withdraw, and never after a decision.
- **Money** (ARCHITECTURE §6.3):
  - use `decimal` in C# and `HasPrecision(18,4)` in the database, never `double` or `float`;
  - amounts are **decimal strings** with `currencyCode` in REST requests, responses and events, never JSON numbers;
  - scale is validated against the market's `CurrencyDecimals`, and no currency is assumed to have 2 decimals;
  - currency is derived from the market and never accepted from the client;
  - validate amount strings exactly as in §6.3.1;
  - SQLite doesn't enforce decimal precision (§6.3.2), so enforce scale in validation and domain invariants;
  - **aggregate and compare money only through EF Core LINQ** (exact `ef_sum` and `ef_compare`), never raw SQL;
  - never sum amounts across currencies, and don't add foreign-exchange conversion;
  - exposure uses the D24 definitions and is never labelled as a reserve or confirmed obligation.
- **Markets** come from configuration and are validated through `IMarketCatalog`. Never hard-code market-specific logic (no `if (market == "SG")`).
- No MediatR, no generic repositories, and no speculative abstractions.

## Security and data integrity

- **Server-side authorization only.** Angular guards are UX, not security.
  - Every endpoint has a role policy: `Claimant`, `ClaimsOfficer` or `Manager`.
  - Every claim and report query applies the server-side `MarketAccessScope`: ownership for claimants, and authorised markets for officers and managers.
  - A claim outside the caller's scope returns 404. A request for a market the caller isn't authorised for returns 403. An unsupported market code returns 400.
- **Input validation** on every command:
  - amounts and their decimal scale;
  - dates;
  - text lengths;
  - market codes.

  Errors are returned as RFC 7807 `ProblemDetails`.
- **Audit trail:** every state change writes an append-only `ClaimActivity` in the same transaction, with `Visibility` set to Public or Internal. There are no update or delete paths.
- **Confidentiality** (D21, ARCHITECTURE §6.2):
  - claimants must never receive Internal activities, internal notes, assignment history or staff identities;
  - filter this in backend queries and response mapping, never only in the frontend;
  - keep the claimant-facing `decisionExplanation` separate from `internalNotes`.
- **Concurrency:** every state-changing command checks `Claims.Version` and returns 409 on mismatch.
- **Secrets and data:**
  - never commit secrets, credentials, real personal data or database files (`*.db`);
  - the JWT signing key (`Jwt:SigningKey`) and the demo user password (`Seed:DemoUserPassword`) come only from .NET user-secrets or environment variables (D22);
  - store only password hashes, never plain text;
  - seed data is fictional only (`@demo.local`).

## Build and test discipline

- Run the build and the tests at the end of **every milestone**: `dotnet build` and `dotnet test` from the repo root, plus the Angular build and tests once the frontend exists.
- **Never say tests passed, or that a build succeeded, unless the command was actually run in this session.** Report real output, including failures and skipped steps.
- Add or update xUnit tests for business rules as part of each milestone: transitions, money, market scoping and authorization.

## AI working journal

- [journal/AI_WORKING_JOURNAL.md](journal/AI_WORKING_JOURNAL.md) records **genuine** decisions and the reasoning behind them.
- After any significant architectural or implementation decision, remind the author to update it.
- Only record decisions the author has approved. Never invent entries, reasoning or approvals, and mark clearly what was proposed versus what was decided.

## Git

- **Never commit, tag or push without the author's explicit approval.** Leave changes in the working tree for review.
- A local tag, `backend-prototype-snapshot`, preserves an earlier, discarded prototype. It is for reference only and isn't the basis for new work.
