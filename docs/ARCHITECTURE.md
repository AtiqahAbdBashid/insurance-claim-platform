# Insurance Claims Management Platform — Architecture

Status: **All milestones (0–5) implemented, 2026-11-27.** This document describes the final implementation. Sections marked *Recommendation* describe future work that is **not** implemented. An earlier discarded prototype is preserved under the local git tag `backend-prototype-snapshot`. All decisions D1–D38 were approved by the author.
Scope: 2–3 hour technical assessment prototype

---

## 0. Final implementation overview

### 0.1 System context

```mermaid
flowchart LR
    C[Claimant] -->|HTTPS, browser| UI
    O[Claims officer] -->|browser| UI
    M[Manager] -->|browser| UI
    UI[Angular SPA<br/>frontend/claims-web] -->|REST + JWT bearer<br/>JSON, decimal strings| API[ASP.NET Core API<br/>modular monolith]
    API -->|EF Core| DB[(SQLite<br/>claims.db)]
    API -.->|optional, async<br/>outbox dispatcher| K[(Kafka<br/>claims.lifecycle.v1)]
    K -.-> X[Downstream consumers<br/>not part of this project]
```

### 0.2 Components (as built)

```mermaid
flowchart TB
    subgraph Host[ClaimsPlatform.Api]
      E1[Auth endpoints · Identity module] --- E2[ClaimsEndpoints] --- E3[ReportingEndpoints]
      EH[ApiExceptionHandler → ProblemDetails] --- RL[Rate limiter · CORS · OpenAPI]
    end
    subgraph Modules
      ID[Identity<br/>User, JWT, CurrentUserScope, UserDirectory]
      CL[Claims<br/>Claim aggregate, lifecycle, events, ClaimsService, contracts]
      RP[Reporting<br/>read-only queries]
    end
    SK[SharedKernel<br/>markets, money rules, roles, MarketAccessScope, errors]
    subgraph Infra[Infrastructure]
      CTX[AppDbContext<br/>migrations, UTC convention, outbox staging in SaveChanges]
      SEED[DemoDataSeeder]
      DISP[OutboxDispatcher → OutboxProcessor → IIntegrationEventPublisher<br/>KafkaIntegrationEventPublisher]
    end
    Host --> ID & CL & RP
    CL --> SK
    RP --> CL & SK
    ID --> SK
    Infra --> ID & CL & SK
```

The Claims and Reporting modules have **no ASP.NET Core dependency** (D29): their HTTP endpoints live in the host.

### 0.3 Role and market access (enforced on the server)

| Capability | Claimant | ClaimsOfficer | Manager |
|---|---|---|---|
| Claims visible | Own claims only | Home market | Authorised markets (home + grants) |
| Submit / respond / withdraw | ✔ (own; respond only when asked; withdraw before a decision) | — | — |
| Self-assign an unassigned claim | — | ✔ | — |
| Assign / reassign | — | — | ✔ (officer in the claim's market) |
| Request info / approve / reject | — | ✔ (assignee only) | — |
| Settle | — | ✔ (assignee) | ✔ |
| Activity view | Public entries, staff identities redacted | All entries | All entries |
| `/reports/dashboard`, `/reports/exposure` (financial) | — | — | ✔ |
| `/reports/workload`, `/reports/performance` | — | ✔ home market (D36) | ✔ |
| Officer directory | — | — | ✔ |

Outside your scope → **404**. Wrong role or an unauthorised market filter → **403**. Unknown market → **400**.

### 0.4 Synchronous vs asynchronous

| Operation | Mode | Notes |
|---|---|---|
| Login, queries, claim commands, reports | **Synchronous REST** | Each command is one database transaction: claim row + `ClaimActivities` + `OutboxMessages` |
| Integration-event publishing | **Asynchronous**, optional | `OutboxDispatcher` (BackgroundService) → Kafka. Off by default. Claim commands never wait for, or depend on, Kafka |

### 0.5 Implemented vs recommended

**Implemented:** everything in §0.1–§0.4 and §1–§14.

**Recommendations (not implemented):** see §15. Examples: multi-instance dispatch, production auth, managed database, consumer services.

---

## 1. Context

| User group | Needs |
|---|---|
| **Claimant** | Submit motor/property claims, track progress, respond to information requests, withdraw |
| **ClaimsOfficer** | Work a queue of claims in their market: assess, request information, approve or reject, settle |
| **Manager** | Assign/reassign claims, see officer workload, status distribution and outstanding liability exposure across their authorised markets |

**Stack:** Angular + TypeScript · ASP.NET Core Web API (.NET 10 LTS) · EF Core · SQLite · Swagger/OpenAPI · xUnit · Kafka (contracts + outbox now, broker later).

---

## 2. Decision log

| # | Decision | Reasoning |
|---|---|---|
| D1 | **Modular monolith** — Identity, Claims, Reporting modules in one deployable | Gives clear boundaries and a path to extraction without distributed-systems overhead that a 3-hour build can't justify. |
| D2 | **Markets are configuration + reference data**, not code. Demo set: SG, MY, HK, AU, TH, ID | These six are **prototype assumptions**, not confirmed business markets. Adding a market must be a config change, never a code change (see §4). |
| D3 | **JWT bearer auth with seeded fictional demo users** | Demonstrates role-based authorization end to end without the time cost of an identity provider. Replaceable by OIDC later because the API only depends on standard claims (`sub`, `role`, `markets`). |
| D4 | **Three roles: `Claimant`, `ClaimsOfficer`, `Manager`** | Matches the business user groups exactly; no speculative roles. |
| D5 | **Authorization enforced in the API**, Angular guards are UX only | The browser is untrusted. Every endpoint has a role policy, and every claim query is filtered by a server-side access scope (ownership + market). |
| D6 | **Task-based commands** (`/approve`, `/reject`, …) instead of `PATCH status` | Each business action gets its own validation, authorization and a single meaningful audit entry. |
| D7 | **State machine inside the `Claim` aggregate.** It also enforces business permissions (ownership, assignee, manager-only reassignment) through transport-agnostic domain exceptions. The domain has no HTTP types or status codes; the API layer maps exceptions to responses (§8.0). | One source of truth for valid transitions; trivially unit-testable; impossible to bypass from a controller. |
| D8 | **Append-only `ClaimActivity` written in the same transaction** as the change | The audit trail can never disagree with the claim state. No update/delete paths exist. |
| D9 | **Transactional outbox + pluggable `IIntegrationEventPublisher`** | Events are persisted atomically with state changes, so nothing is lost or phantom-published. A logging publisher ships now; a Kafka producer is a drop-in implementation selected by config. No broker setup until the core is complete. |
| D10 | **`decimal` for money in C#; amounts are decimal strings on the wire; precision follows each currency's `CurrencyDecimals`; currency comes from the market** (§6.3) | Avoids binary floating-point error both on the server and in JavaScript clients. The client never chooses the currency, so it can't mismatch the market. No currency is assumed to have two decimal places. |
| D11 | **No cross-currency totals; foreign-exchange conversion deferred beyond the MVP** | Without exchange rates, summing SGD and IDR is meaningless. Exposure is always aggregated per market and currency. |
| D12 | **Single `AppDbContext`, per-module EF configurations** | Pragmatic for one SQLite file. Module ownership is preserved through configuration classes and public module interfaces. |
| D13 | **No MediatR / generic repositories** | Application services on EF Core are sufficient and keep the code readable in the time available. |
| D14 | **Teams replaced by market scope** | A Manager's "team" is the officers in their authorised markets. Avoids a Team entity that adds no rule in this scope. |
| D15 | **Current assignment stored on `Claims.AssignedOfficerId`; assignment history recorded as `ClaimActivities`.** No `ClaimAssignments` table. | Business rules only need the current assignee. History is an audit concern that the append-only activity log already covers. Fewer tables and joins for the MVP. |
| D16 | **Claim reference generated by the application, guaranteed unique by a database constraint.** No `ClaimNumberSequences` table. | A sequence table adds locking and contention handling that SQLite and a 3-hour build don't need. The unique index is the correctness guarantee. The format is in §6.1. |
| D17 | **Decision fields stay on `Claims`** (`ApprovedAmount`, `DecisionExplanation`, `DecidedAt`). No `ClaimDecisions` table. | A claim has at most one decision, and decided claims are final. A separate table would add a join without enforcing any extra rule. The decision's actor and time are also recorded in `ClaimActivities`. |
| D18 | **Documents and file uploads deferred.** The MVP supports **text-only** additional information submissions, stored as `ClaimActivities`. No `ClaimDocuments` table. | File storage, size and type validation, and malware concerns are out of proportion to the assessment. Text responses fully exercise the information-request workflow. A claimant can submit information **only in response to an officer's request, while the claim is `PendingInformation`**. Unprompted submissions are deferred. |
| D19 | **`OutboxMessages` and `ClaimActivities.Visibility` retained** as specified | The outbox is required for reliable event publishing (D9). `Visibility` is required so claimants never see internal entries (§11). |
| D20 | **`global.json` pins the installed .NET 10 SDK** (`10.0.404`, `rollForward: latestPatch`). It is created at the start of backend implementation, **after re-checking the installed SDK version** with `dotnet --list-sdks`. | .NET 11 is also installed on the dev machine, and without a pin `dotnet --version` in this repo reports 11.0.100. `latestPatch` allows security patches within 10.0.4xx but never a feature band or major version change. |
| D21 | **Activity visibility is enforced in the backend** (§6.2). Claimants see status changes, information requests, their own responses, official decisions and settlement. Internal assessment notes, assignment history and staff-only content stay confidential. **Claimant-facing decision explanations are stored separately from internal officer notes.** | Confidential content must never reach the browser, so it is removed in the server-side query and response mapping, not hidden by the UI. Keeping explanation and notes in separate fields means officers can write candid notes without risk of disclosing them. Internal notes are captured only during approve and reject. **A standalone internal-notes endpoint is deferred beyond the MVP.** |
| D22 | **JWT signing key supplied by .NET user-secrets (local) or an environment variable.** Never committed. The app refuses to start if the key is missing or too short. | Secrets don't belong in source control. Failing fast prevents running with an insecure default. The local setup steps are in the README. |
| D23 | **Seed data is fictional and built to exercise reporting.** It includes **two claimants and two officers in Singapore**, and one of each in every other market (§12). Only password hashes are stored. | Two SG officers show a real workload comparison. Two SG claimants show that one claimant can't see another's claims. Claims cover different statuses, assignments and amounts. |
| D24 | **Exposure definitions** (§8.3):<br>• **Open claimed exposure** = claimed amounts of `Submitted`, `UnderReview` and `PendingInformation` claims.<br>• **Approved unpaid liability** = approved amounts of `Approved` claims awaiting settlement.<br>• **Combined indicative outstanding exposure** = the sum of the two, which never overlap.<br>`Settled`, `Rejected` and `Withdrawn` claims are excluded. Everything is reported per market and currency. | Clear, non-overlapping categories that a manager can reconcile. Claimed exposure is **not** an actuarial reserve or a confirmed financial obligation, and must never be labelled as one. |
| D25 | **IDR keeps 2 decimal places, as in ISO 4217.** Other precisions (0 and 3 decimals) are tested with **isolated unit tests** that use test-only market definitions. There is no seventh production market. | Follows the standard. Proves the precision logic is driven by configuration without adding demo scope. |
| D26 | **Angular CLI deferred until the frontend milestone, then installed per project with a pinned version** (as a devDependency, run through `npx ng`), not globally | Reproducible builds and no machine-wide dependency. Nothing is installed during the backend milestones. |
| D27 | **Login hardening:**<br>• every login runs exactly one PBKDF2 verification, using a per-process dummy hash when the email is unknown;<br>• unknown email, wrong password and inactive account get an identical 401 ProblemDetails;<br>• built-in ASP.NET Core rate limiting on `POST /api/auth/login`: a fixed window per client IP, 10 attempts per 60 s by default, configurable under `RateLimiting:Login`, 429 ProblemDetails with `Retry-After`. | Reduces account enumeration through response content or timing, and slows password guessing, using only framework features. |
| D28 | **The backend API contract is authoritative for frontend integration** (§8.4). Backend GUIDs, seed data and reporting figures win over the temporary UI-prototype mock. | The mock was built for design approval only. The API is the system of record. |
| D29 | **Claims HTTP endpoints live in the API host** (`Api/Endpoints/ClaimsEndpoints.cs`). The Claims module has no ASP.NET Core dependency | Keeps the domain and application layers transport-agnostic (the D7 condition) without an extra abstraction |
| D30 | **Staff-only `claimant {id, fullName}` field on claim responses.** It is omitted entirely from claimant-facing responses, which carry no staff identities or other people's personal data | Staff queues need the claimant's name; claimants don't need data about themselves echoed back or about anyone else |
| D31 | **Paginated claim list** `{ items, page, pageSize, totalCount }`: `pageSize` 1–100 (default 20), newest first. **201 Created + `Location`** for submission. **`assignedTo` = `me` / `unassigned` / officer id**, staff only, applied *within* the caller's access scope | Bounded responses, standard REST semantics, and filters that can only narrow (never widen) scope |
| D32 | **Outbox persistence delivered in milestone 2; dispatch and Kafka publishing deferred to milestone 5** | Events are captured reliably now; delivery infrastructure is added later without changing domain code |
| D33 | **`ClaimSubmitted` is the only event on creation.** `ClaimStatusChanged` represents transitions between existing lifecycle states | Creation is not a transition; consumers get one unambiguous creation event |
| D34 | **Reporting additions approved:**<br>• dashboard `totalClaims` and `unassignedClaims`;<br>• exposure `openClaimCount` and `approvedUnpaidClaimCount`;<br>• completed claims excluded from current workload;<br>• UTC timestamp converter (all API timestamps end in `Z`). | Clearer summaries. Workload stays a pure current snapshot. Unambiguous instants for clients |
| D35 | **Historical performance endpoint** `GET /reports/performance?market=&from=&to=`, Manager only. Built from `ClaimActivities` and attributed to the **actual actor**. Officer metrics: approvals, rejections, settlements, decisions (approvals + rejections), mean and median days from submission to decision (null when there are none). Manager settlements are listed separately. Window in UTC: `from` inclusive, `to` exclusive. No rankings, targets or SLAs | Meets the assessment's team-performance visibility requirement with exact, auditable attribution |
| D36 | **Officers may read `/reports/workload` and `/reports/performance`, restricted to their home market.** `/reports/dashboard` and `/reports/exposure` stay Manager-only | Gives officers the team visibility the assessment requires without exposing financial exposure. It reuses the `Staff` policy and the existing `MarketAccessScope` (an officer's scope is just their home market) |
| D37 | **Frontend integration (milestone 4):** typed `HttpClient` services per API area, with the base URL in `src/environments/environment.ts` (`http://localhost:5186`). JWT bearer via a functional interceptor; the token and expiry are kept in `sessionStorage` (§8.5); `/api/auth/me` restores the session at app start; role route guards are for usability only. The mock persona switcher and all mock data were removed; nothing falls back to mock data | One authoritative contract (D28), minimal dependencies, and a clearly stated MVP security posture |
| D38 | **Event publishing (milestone 5):**<br>• `OutboxDispatcher` (BackgroundService) → `OutboxProcessor` (bounded batch, oldest first, mark `ProcessedAt` only after broker acknowledgement, stop at the first failure) → `IIntegrationEventPublisher`;<br>• `KafkaIntegrationEventPublisher` (Confluent.Kafka 2.16.0, `acks=all`, idempotent producer, key = claimId, the stored envelope unchanged);<br>• capped exponential backoff;<br>• **`Messaging:Provider=None` (default) registers no publisher and no dispatcher.** Events are retained, and no logging publisher is ever presented as delivery. This supersedes the 'logging publisher' wording in D9 | Reliable at-least-once delivery without making Kafka a dependency of synchronous claim operations. Honest about what has actually been published |

---

## 3. Modules

```
┌──────────────────────── ClaimsPlatform.Api (host) ────────────────────────┐
│  JWT · Authorization policies · Swagger · ProblemDetails · CORS           │
├──────────────┬──────────────────────────────┬─────────────────────────────┤
│  Identity    │  Claims                      │  Reporting (read-only)      │
│  Users,      │  Claim aggregate, lifecycle, │  Dashboard, workload,       │
│  login,      │  activity log, outbox events │  exposure — market-filtered │
│  IUserDirectory                             │                             │
├──────────────┴──────────────────────────────┴─────────────────────────────┤
│  SharedKernel: IMarketCatalog, MarketAccessScope, ICurrentUser, Money     │
│  Infrastructure: AppDbContext, migrations, seeding, outbox, Kafka dispatch │
└───────────────────────────────────────────────────────────────────────────┘
```

Module communication is via public interfaces only (e.g. Claims → `IUserDirectory.GetActiveOfficer(id)`).

---

## 4. Multi-market design

### 4.1 Principles

1. **Market definitions live in configuration** (`appsettings.json → Markets`) and are upserted into a `Markets` reference table at startup. The table gives foreign-key integrity; config is the source of truth.
2. **No `if (market == "SG")` anywhere.** Anything that varies per market — currency, currency minor units, time zone, active flag — is a property of `MarketDefinition`. The claim reference prefix is the market code itself. Future market-specific rules (e.g. approval thresholds, max claim age) are added as new properties on that definition, read generically.
3. **All market validation goes through `IMarketCatalog`** (`IsSupported(code)`, `Get(code)`, `GetActive()`), so validators, seeding and authorization share one definition.
4. **Market access is a server-side scope**, computed once per request and applied to every claim/reporting query.

### 4.2 Configuration

```json
"Markets": [
  { "Code": "SG", "Name": "Singapore",  "CurrencyCode": "SGD", "CurrencyDecimals": 2, "TimeZone": "Asia/Singapore",   "IsActive": true },
  { "Code": "MY", "Name": "Malaysia",   "CurrencyCode": "MYR", "CurrencyDecimals": 2, "TimeZone": "Asia/Kuala_Lumpur", "IsActive": true },
  { "Code": "HK", "Name": "Hong Kong",  "CurrencyCode": "HKD", "CurrencyDecimals": 2, "TimeZone": "Asia/Hong_Kong",   "IsActive": true },
  { "Code": "AU", "Name": "Australia",  "CurrencyCode": "AUD", "CurrencyDecimals": 2, "TimeZone": "Australia/Sydney", "IsActive": true },
  { "Code": "TH", "Name": "Thailand",   "CurrencyCode": "THB", "CurrencyDecimals": 2, "TimeZone": "Asia/Bangkok",     "IsActive": true },
  { "Code": "ID", "Name": "Indonesia",  "CurrencyCode": "IDR", "CurrencyDecimals": 2, "TimeZone": "Asia/Jakarta",     "IsActive": true }
]
```

**Adding a market** = add one config entry → restart → seeded into `Markets` → immediately valid for users, claims and reports. No migration, no code change.
**Retiring a market** = `IsActive: false` → no new claims or users; existing claims stay readable and reportable.

`CurrencyDecimals` follows ISO 4217 minor units. All six demo currencies, including IDR, use 2 (D25). Other precisions are covered by unit tests with test-only market definitions, not by adding a production market.

### 4.3 Access rules

| Role | Home market (`Users.MarketCode`) | Authorised markets | Claim visibility |
|---|---|---|---|
| Claimant | Required | = home market | Own claims only |
| ClaimsOfficer | Required | = home market (exactly one) | All claims in their market |
| Manager | Required | Home market **plus** rows in `UserMarketAccess` | All claims in any authorised market |

`MarketAccessScope` (built from the authenticated user) exposes `AuthorisedMarkets` and `ClaimantId?`. Every claim query starts from `scope.Apply(db.Claims)`.

### 4.4 Market rules on writes

- **Submit:** the claim's market is set **server-side from the claimant's home market**, which is the market where the claim is submitted. The client cannot supply it. Currency is set from the market definition.
- **Assign/reassign:** the target officer must be active, a `ClaimsOfficer`, and in the **same market as the claim**. The assigning Manager must be authorised for that market.
- **Officer actions:** allowed only where `claim.MarketCode == officer.MarketCode` and the officer is the assignee.
- **Amount scale:** validated against `CurrencyDecimals` for the claim's market.

### 4.5 Market filter semantics (claims list & reporting)

| `?market=` | Result |
|---|---|
| omitted | All of the caller's authorised markets |
| supported **and** authorised | That market only |
| supported but **not** authorised | **403 Forbidden** |
| not a supported code | **400 Bad Request** (ProblemDetails listing valid codes) |

Single-claim access outside scope returns **404**, so the API doesn't reveal whether the claim exists.

---

## 5. Domain model

```mermaid
erDiagram
    Markets ||--o{ Users : "home market"
    Markets ||--o{ Claims : "submitted in"
    Markets ||--o{ UserMarketAccess : ""
    Users   ||--o{ UserMarketAccess : "manager authorised for"
    Users   ||--o{ Claims : "claimant submits"
    Users   ||--o{ Claims : "officer assigned"
    Claims  ||--o{ ClaimActivities : "audit trail"
    Users   ||--o{ ClaimActivities : "actor"
```

| Entity | Module | Notes |
|---|---|---|
| `Market` | SharedKernel | Reference data seeded from config |
| `User` | Identity | Role, home market, active flag |
| `UserMarketAccess` | Identity | Extra authorised markets (Managers) |
| `Claim` | Claims | Aggregate root: lifecycle, amounts, **current** assignment, decision fields, `Version` (D15, D17) |
| `ClaimActivity` | Claims | Append-only; `Visibility` = `Public` or `Internal`. Also the record of assignment history and text information submissions (D15, D18) |

Not in the MVP: `ClaimAssignments`, `ClaimDecisions`, `ClaimNumberSequences`, `ClaimDocuments` (D15–D18).
| `OutboxMessage` | Infrastructure | Pending integration events |

---

## 6. Database schema (SQLite via EF Core)

```sql
Markets          (Code TEXT(2) PK, Name, CurrencyCode TEXT(3), CurrencyDecimals INT,
                  TimeZone TEXT, IsActive BOOL)

Users            (Id GUID PK, Email TEXT UNIQUE, FullName, PasswordHash,
                  Role TEXT,                         -- Claimant | ClaimsOfficer | Manager
                  MarketCode TEXT(2) FK→Markets,     -- home market (required)
                  IsActive BOOL, CreatedAt)
  IX (Role, MarketCode)

UserMarketAccess (UserId GUID FK→Users, MarketCode TEXT(2) FK→Markets,
                  PK (UserId, MarketCode))

Claims           (Id GUID PK,
                  ClaimNumber TEXT(20) UNIQUE,       -- see §6.1, e.g. SG-2026-7K3M9QXD
                  ClaimantId GUID FK→Users,
                  ClaimType TEXT,                    -- Motor | Property
                  MarketCode TEXT(2) FK→Markets,
                  CurrencyCode TEXT(3),              -- snapshot from market at submission
                  PolicyNumber TEXT, IncidentDate DATE, Description TEXT,
                  ClaimedAmount  DECIMAL(18,4),      -- scale validated per currency (§6.3)
                  ApprovedAmount DECIMAL(18,4) NULL,
                  Status TEXT,
                  AssignedOfficerId GUID NULL FK→Users, -- current assignee only (D15)
                  DecisionExplanation TEXT(2000) NULL, -- claimant-facing; decision fields live here (D17, D21)
                  SubmittedAt, UpdatedAt, DecidedAt NULL, SettledAt NULL,
                  Version INTEGER)                   -- optimistic concurrency token
  IX (MarketCode, Status) · IX (AssignedOfficerId, Status) · IX (ClaimantId)

ClaimActivities  (Id GUID PK, ClaimId FK→Claims, ActorUserId FK→Users, ActorRole TEXT,
                  Action TEXT, FromStatus NULL, ToStatus NULL, Notes TEXT(2000) NULL,
                  Visibility TEXT,                   -- Public | Internal (D19)
                  OccurredAt)
  IX (ClaimId, OccurredAt)

OutboxMessages   (Id GUID PK, EventType TEXT, MarketCode TEXT(2), AggregateId GUID,
                  Payload TEXT /*JSON*/, OccurredAt, ProcessedAt NULL,
                  Attempts INT, LastError NULL)
  IX (ProcessedAt, OccurredAt)
```

### 6.1 Claim reference generation (D16)

- **Format:** `{MarketCode}-{yyyy}-{8 random Crockford base32 characters}`, for example `SG-2026-7K3M9QXD`. This alphabet leaves out the easily confused characters I, L, O and U.
- **Generation:** the application creates the reference at submission. The year comes from the submission date in the market's time zone.
- **Uniqueness:** enforced at the database level by a unique index on `Claims.ClaimNumber`.
- **Only duplicate references are retried:** `IClaimNumberConflictDetector` (SQLite implementation in Infrastructure) classifies a failed insert by structured error codes, `SqliteErrorCode` 19 (SQLITE_CONSTRAINT) and `SqliteExtendedErrorCode` 2067 (SQLITE_CONSTRAINT_UNIQUE). Foreign-key (787), NOT NULL (1299), CHECK and other errors propagate immediately without a retry.
  - **Known limitation:** SQLite exposes no structured constraint or index name, so the violated column is identified from SQLite's fixed message text `UNIQUE constraint failed: Claims.ClaimNumber`. Regression tests pin this against real SQLite errors. Moving to another database means adding a detector for it, for example one using SQL Server error 2601/2627 and the index name.
- **Bounded retry:** if an insert hits a unique-constraint violation on `ClaimNumber`, a new reference is generated and the insert retried, **at most 3 attempts in total**. If all attempts fail, the request returns **500** `ProblemDetails` and an error is logged. Practically this should never happen.
- **Collision risk:** about 1.1 × 10¹² possible references per market per year, so collisions are practically impossible. The constraint is still the guarantee.
- **Trade-off:** references aren't sequential. A gap-free sequence isn't an MVP requirement.

### 6.2 Activity actions and visibility (D21)

| `Action` | Written by | `Notes` content | `Visibility` |
|---|---|---|---|
| `Submitted` | Submit | none | Public |
| `Assigned` / `Reassigned` | Assign (D15) | Previous and new officer | **Internal** (assignment history) |
| `InformationRequested` | RequestInformation | Officer's question to the claimant | Public |
| `InformationProvided` | Respond (D18) | Claimant's text submission | Public |
| `Approved` | Approve | Approved amount, currency and the **claimant-facing explanation** | Public |
| `Rejected` | Reject | The **claimant-facing explanation** | Public |
| `InternalNote` | Approve / Reject, when `internalNotes` is supplied | The officer's internal assessment notes | **Internal** |
| `Withdrawn` | Withdraw | none | Public |
| `Settled` | Settle | none (the status change is the settlement update) | Public |

**Enforcement (server-side only):**
- `GET /claims/{id}/activities` filters on `Visibility = Public` in the database query when the caller is a Claimant. Internal rows are never loaded into a claimant response.
- **The claimant view of a claim** (`GET /claims`, `GET /claims/{id}`) leaves out `assignedOfficer` and all internal fields. Claimant-visible activities show the actor's **role**, such as "Claims officer", not staff names or ids.
- **Separate fields for decisions:**
  - the claimant-facing explanation is stored in `Claims.DecisionExplanation` and the Public decision activity;
  - internal notes are stored only in an Internal `InternalNote` activity.

  Neither field is ever copied into the other.
- **Integration events** (§9) carry only the claimant-facing explanation, never internal notes.
- API tests must check that a claimant never receives Internal content.

### 6.3 Financial amounts (D10, D11)

- **C#:** `decimal` everywhere. Never `double` or `float`.
- **Database:** the intended precision is `DECIMAL(18,4)`, configured with `HasPrecision(18,4)`, so a market whose currency has up to 4 decimal places can be added without a schema change. The actual allowed scale comes from `Markets.CurrencyDecimals`. **On SQLite this precision isn't enforced; see the verified behaviour below.**
- **On the wire:** in REST requests, REST responses and event payloads, amounts are **decimal strings** accompanied by `currencyCode`.
  - Example: `{ "amount": "4200.50", "currencyCode": "SGD" }`.
  - Responses format amounts to exactly the currency's `CurrencyDecimals`. With 2 decimals, SGD shows as `"4200.50"`; a currency with 0 decimals would show as `"1500000"`.
- **Aggregation:** liability exposure is aggregated **per market and currency**. Different currencies are never summed into one total. Foreign-exchange conversion is deferred beyond the MVP.

#### 6.3.1 Amount string validation

Every monetary request field (`claimedAmount`, `approvedAmount`) is validated in this order. Any failure returns **400** `ProblemDetails`, with an error naming the field, so the request never reaches the domain.

| # | Rule | Accepted | Rejected |
|---|---|---|---|
| 1 | Must be a JSON **string**. Required fields must be present and non-null | `"4200.50"` | `4200.5` (number), `null`, missing |
| 2 | Must match `^(0\|[1-9][0-9]{0,13})(\.[0-9]{1,4})?$`: ASCII digits, an optional single `.`, **at most 14 integer digits and 4 fraction digits** | `"0.50"`, `"12"`, `"99999999999999.99"` | `""`, `" 12"`, `"12 "`, `"+12"`, `"-12"`, `"1e3"`, `"1,200.00"`, `"1 200"`, `".5"`, `"5."`, `"007"`, `"١٢"` (non-ASCII digits), `"NaN"` |
| 3 | Parsed with `decimal.Parse(…, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)`. Never culture-sensitive, never through `double` | n/a | n/a |
| 4 | **Scale ≤ the claim's currency `CurrencyDecimals`.** Trailing zeros count, so input must be canonical for its currency | SGD `"4200.5"`, `"4200.50"` | SGD `"4200.505"`, SGD `"4200.500"`. A 0-decimal currency would reject `"100.0"` |
| 5 | **Range:** value > 0, with at most 14 integer digits. For a 2-decimal currency the smallest value is `0.01` and the largest is `99999999999999.99` | SGD `"0.01"` | `"0"`, `"0.00"`, `"100000000000000"` (15 digits) |
| 6 | Business rule: `approvedAmount ≤ claimedAmount` of the same claim, in the same currency by construction | n/a | `approvedAmount` greater than claimed |

Implementation note: in .NET regular expressions `\d` matches any Unicode digit, so the pattern uses `[0-9]`, or `RegexOptions.ECMAScript`. The domain also checks rules 4–6 as invariants, so no code path can persist an amount the API would reject. Responses always format to exactly `CurrencyDecimals` places, for example SGD `"4200.50"`.

#### 6.3.2 Verified EF Core 10 + SQLite behaviour

Verified on 2026-11-27 with a throwaway probe: .NET SDK 10.0.404, `Microsoft.EntityFrameworkCore.Sqlite` 10.0.15, in-memory SQLite, run outside the repository.

| Observation | Result | Consequence |
|---|---|---|
| Column type generated for `decimal` with `HasPrecision(18,4)` | `"Amount" TEXT NOT NULL`. The precision isn't in the DDL | SQLite **doesn't enforce** precision or scale |
| Storage class of values | `text`; written in canonical invariant form (`4200.50m` is stored as `"4200.5"`, `10m` as `"10.0"`) | Exact values, but formatting to currency precision is the API's job |
| Writing `1.23456789m` to a `(18,4)` column | Stored and read back unchanged as `1.23456789` | **Neither EF Core nor SQLite rounds or rejects.** Scale rules must be enforced by validation and domain invariants (§6.3.1) |
| LINQ `==`, `>`, `OrderBy` | Work. Comparisons translate to `ef_compare(...)`; ordering is numeric, not text order | Filtering and sorting on amounts in LINQ is safe |
| LINQ `Sum`, `Max`, `GroupBy` + `Sum` | Work. They translate to `ef_sum(...)` and `ef_max(...)`, functions EF Core registers on its connection and computes with `System.Decimal`. `0.1 + 0.2` = `0.3` exactly | **Exposure can be aggregated in the database through EF Core LINQ** without floating-point conversion |
| **Raw SQL** `SUM(Amount)`, the same data outside EF | Returns `real`; `0.1 + 0.2` = `0.30000000000000004` | **Never aggregate or compare money in raw SQL** (`FromSql`, `ExecuteSql`, or external tools such as the `sqlite3` CLI). External tools also don't have the `ef_*` functions |

**Rules that follow:**
- All money queries go through EF Core LINQ.
- No raw SQL touches monetary columns.
- An xUnit integration test pins this behaviour by checking an exact `ef_sum` total (for example `0.1 + 0.2 == 0.3`) on SQLite, so a provider change that breaks it fails the build.

**Notes**
- Enums are stored as strings (readable, safe to reorder).
- All timestamps are stored in UTC. The market `TimeZone` is used only for display and date validation. Because SQLite has no time-zone type, an EF Core convention marks every `DateTime` as UTC on read, so the API always serialises `…Z` (fixed in milestone 3, §11.1).
- `CurrencyCode` is snapshotted on the claim so historical claims are unaffected if market config changes.
- **SQLite and `decimal`:** see §6.3.2. EF Core stores decimals as exact TEXT, and translates LINQ comparisons and aggregates into exact `System.Decimal` functions. Precision isn't enforced by SQLite. On SQL Server or PostgreSQL, `HasPrecision(18,4)` maps to a native `DECIMAL(18,4)` with no code change.

---

## 7. Claim lifecycle

```mermaid
stateDiagram-v2
    [*] --> Submitted
    Submitted --> UnderReview : Assign
    UnderReview --> PendingInformation : RequestInformation
    PendingInformation --> UnderReview : Respond
    UnderReview --> Approved : Approve
    UnderReview --> Rejected : Reject
    Approved --> Settled : Settle
    Submitted --> Withdrawn : Withdraw
    UnderReview --> Withdrawn : Withdraw
    PendingInformation --> Withdrawn : Withdraw
    Rejected --> [*]
    Settled --> [*]
    Withdrawn --> [*]
```

| From | Action | To | Actor | Guards |
|---|---|---|---|---|
| Submitted | Assign | UnderReview | Manager (authorised for market) or ClaimsOfficer self-assign | Officer active, same market as claim |
| UnderReview, PendingInformation | Reassign | *unchanged* | Manager | Same as Assign; `Reassigned` activity records previous and new officer (D15) |
| UnderReview | RequestInformation | PendingInformation | Assigned officer | Message required |
| PendingInformation | Respond | UnderReview | Owning claimant | Only after an officer's request. Text message required, 1–2000 chars; no attachments; unprompted submissions deferred (D18) |
| UnderReview | Approve | Approved | Assigned officer | `0 < approved ≤ claimed`; scale ≤ `CurrencyDecimals`; claimant-facing explanation optional; internal notes optional (D21) |
| UnderReview | Reject | Rejected | Assigned officer | Claimant-facing explanation required; internal notes optional (D21) |
| Approved | Settle | Settled | Assigned officer, or a Manager authorised for the claim's market | none |
| Submitted, UnderReview, PendingInformation | Withdraw | Withdrawn | **Owning claimant only** | Caller is the claim's `ClaimantId`. Officers and managers can't withdraw on a claimant's behalf |

### 7.1 States

| State | Terminal? | Meaning |
|---|---|---|
| `Submitted` | No | Lodged by the claimant and awaiting assignment |
| `UnderReview` | No | Assigned and being assessed |
| `PendingInformation` | No | Waiting for the claimant's text response |
| `Approved` | No | Decision made, payment outstanding. Its only exit is `Settle` |
| `Settled` | **Yes** | Approved amount paid |
| `Rejected` | **Yes** | Decision made, no payment |
| `Withdrawn` | **Yes** | Withdrawn by the claimant before any decision |

### 7.2 Complete transition matrix

✔ = valid, giving the resulting state. Any blank cell is invalid and returns **409**: the aggregate raises `InvalidClaimTransitionException`.

| From \ Action | Assign | Reassign | RequestInfo | Respond | Approve | Reject | Settle | Withdraw |
|---|---|---|---|---|---|---|---|---|
| Submitted | ✔ UnderReview | | | | | | | ✔ Withdrawn |
| UnderReview | | ✔ (unchanged) | ✔ PendingInformation | | ✔ Approved | ✔ Rejected | | ✔ Withdrawn |
| PendingInformation | | ✔ (unchanged) | | ✔ UnderReview | | | | ✔ Withdrawn |
| Approved | | | | | | | ✔ Settled | |
| Settled | | | | | | | | |
| Rejected | | | | | | | | |
| Withdrawn | | | | | | | | |

**How state checks and authorization combine:**
- The role and ownership checks (403 or 404) run before the state check (409). A claimant withdrawing someone else's claim gets **404**, not 409.
- Withdrawal is impossible from `Approved`, `Settled`, `Rejected` and `Withdrawn`.
- Approve, reject, request-information and settle also require the caller to be the current assignee, or for settle a manager authorised for the market.

**Outstanding** = `Submitted`, `UnderReview`, `PendingInformation`, `Approved` (not yet settled). This matches the exposure definitions in D24.

---

## 8. API contracts

All routes are under `/api`. Errors use RFC 7807 `ProblemDetails`. State-changing commands carry `version` and return **409** on mismatch. All monetary amounts in requests and responses are decimal strings with `currencyCode` (§6.3).

### 8.0 HTTP error mapping

| Status | When |
|---|---|
| 400 | Validation failure: bad amount format or scale, text length, future incident date, unsupported market code |
| 401 | Missing, invalid or expired token |
| 403 | Wrong role for the endpoint, or a `?market=` filter the caller isn't authorised for |
| 404 | The claim doesn't exist **or** is outside the caller's scope (existence isn't revealed) |
| 409 | Invalid lifecycle transition, or stale `version` |
| 500 | Unexpected error, including exhausted claim-reference retries (§6.1). No internal details are returned |

### 8.1 Auth and reference data

| Method | Route | Roles | Response |
|---|---|---|---|
| POST | `/auth/login` | Anonymous | `{ accessToken, expiresAt, user }` |
| GET | `/auth/me` | Any | `{ id, fullName, role, marketCode, authorisedMarkets[] }` |
| GET | `/markets` | Any | Active markets: `[{ code, name, currencyCode, currencyDecimals }]` |
| GET | `/users/officers?market=` | Manager | Active officers in an authorised market |

JWT claims: `sub`, `role`, `market` (home), `markets` (authorised, multi-valued). Tokens last 60 minutes. Each request re-checks `IsActive` and the authorised markets against the database, so a token can't outlast a revoked market grant.

**Signing key (D22):**
- The key is read from `Jwt:SigningKey`. Locally it's supplied by .NET user-secrets; elsewhere by the environment variable `Jwt__SigningKey`. It's never stored in `appsettings*.json` or committed.
- The app **fails at startup** if the key is missing or shorter than 32 bytes. It uses HMAC-SHA256.
- `Jwt:Issuer` and `Jwt:Audience` aren't secret, so they live in `appsettings.json`.
- The local setup steps are in the README.

### 8.2 Claims

| Method | Route | Roles | Body / Query |
|---|---|---|---|
| POST | `/claims` | Claimant | `{ claimType, policyNumber, incidentDate, description, claimedAmount: "4200.50" }`. **No market or currency field**; both come from the claimant's market. Returns **201 Created** with `Location`. |
| GET | `/claims` | Any (scoped) | `?market=&status=&claimType=&assignedTo=&search=&page=&pageSize=`. `assignedTo` = `me`, `unassigned` or an officer id (staff only). `search` matches the claim reference, and for staff also claimant names. `pageSize` is 1–100 (default 20). Returns `{ items, page, pageSize, totalCount }`, newest first |
| GET | `/claims/{id}` | Any (scoped) | |
| GET | `/claims/{id}/activities` | Any (scoped; claimants see `Public` only) | |
| POST | `/claims/{id}/assign` | Manager, ClaimsOfficer (self, `Submitted` only) | `{ officerId, version }`. Also performs a Manager reassignment when the claim is `UnderReview` or `PendingInformation` |
| POST | `/claims/{id}/request-information` | ClaimsOfficer | `{ message, version }` |
| POST | `/claims/{id}/respond` | Claimant | `{ message, version }`: a text-only additional information submission (D18) |
| POST | `/claims/{id}/approve` | ClaimsOfficer | `{ approvedAmount: "3900.00", decisionExplanation?, internalNotes?, version }` |
| POST | `/claims/{id}/reject` | ClaimsOfficer | `{ decisionExplanation, internalNotes?, version }` |
| POST | `/claims/{id}/withdraw` | Claimant | `{ version }` |
| POST | `/claims/{id}/settle` | ClaimsOfficer, Manager | `{ version }` |

Example claim response, staff view. The claimant view leaves out the staff-only fields `assignedOfficer` and `claimant` entirely (D21). All command responses return the updated claim, including the new `version`:

```json
{
  "id": "…", "claimNumber": "SG-2026-7K3M9QXD", "claimType": "Motor",
  "market": { "code": "SG", "name": "Singapore" },
  "currencyCode": "SGD", "claimedAmount": "4200.50", "approvedAmount": null,
  "status": "UnderReview", "decisionExplanation": null,
  "claimant": { "id": "…", "fullName": "…" }, "assignedOfficer": { "id": "…", "fullName": "…" },
  "incidentDate": "2026-11-20", "submittedAt": "2026-11-21T02:14:00Z", "version": 3
}
```

**Activity response: `GET /claims/{id}/activities`** (a separate endpoint, never embedded in the claim; D21, §6.2). Visibility and identity redaction are applied **on the server**, in the query and the response mapping:

| Field | Staff view (ClaimsOfficer, Manager) | Claimant view |
|---|---|---|
| `id`, `action`, `fromStatus`, `toStatus`, `occurredAt` | ✔ | ✔ |
| `notes` | ✔ | ✔ for Public activities only |
| `visibility` | ✔ (`Public` or `Internal`) | omitted (always Public) |
| `actor.role` | ✔ | ✔ |
| `actor.userId`, `actor.fullName` | ✔ | **omitted** |
| `actor.displayName` | the staff member's full name | `"You"` for the claimant's own entries, `"Claims team"` for any staff entry |
| Internal rows (`Assigned`, `Reassigned`, `InternalNote`) | included | **never loaded or returned** |

```json
// Staff view
{ "id": "…", "action": "Reassigned", "fromStatus": "UnderReview", "toStatus": "UnderReview",
  "notes": "Reassigned from officer … to Marcus Lim (…).", "visibility": "Internal",
  "actor": { "role": "Manager", "userId": "…", "fullName": "Sarah Koh", "displayName": "Sarah Koh" },
  "occurredAt": "2026-11-12T00:18:00Z" }
// Claimant view
{ "id": "…", "action": "InformationRequested", "fromStatus": "UnderReview", "toStatus": "PendingInformation",
  "notes": "Please provide the police report reference number.",
  "actor": { "role": "ClaimsOfficer", "displayName": "Claims team" }, "occurredAt": "2026-11-09T07:30:00Z" }
```

Results are ordered by `occurredAt` ascending. A claim outside the caller's scope returns 404 before any activity is read.

### 8.3 Reporting (dashboard and exposure: Manager only; workload and performance: Manager or ClaimsOfficer for their home market (D36); all honour §4.5)

| Method | Route | Returns |
|---|---|---|
| GET | `/reports/dashboard?market=` | **Claims summary:** `generatedAt` (UTC), `markets`, `totalClaims`, `outstandingClaims` (Submitted + UnderReview + PendingInformation + Approved), `unassignedClaims` (Submitted with no officer), `statusDistribution` (all 7 statuses, zeros included; sums to `totalClaims`), `exposure` (as below) |
| GET | `/reports/workload?market=` | **Current workload snapshot:** per *active* officer in scope (zero-claim officers included), attributed to the **current** assignee: `underReview`, `pendingInformation`, `approvedAwaitingSettlement`, `activeTotal`, `oldestActiveSubmittedAt`, `oldestActiveAgeDays`. Plus `unassigned[]` per market (`count`, oldest). Terminal claims never count |
| GET | `/reports/exposure?market=` | Per market/currency: the three D24 figures plus `openClaimCount` and `approvedUnpaidClaimCount`, and a `disclaimer`. Markets with no qualifying claims return `"0.00"` in their own currency |

**Implementation (milestone 3):**
- **Module:** `ClaimsPlatform.Modules.Reporting`, read-only and HTTP-free. Endpoints are in `Api/Endpoints/ReportingEndpoints.cs` (D29).
- **Queries:** `AsNoTracking` queries grouped by market and status in the database. Decimal sums use EF Core's exact `ef_sum` (§6.3.2). Combining the three exposure figures uses C# `decimal`.
- **No caching:** results always reflect the latest committed data.
- **Access:** dashboard and exposure are Manager only. Workload and performance are open to Managers and to ClaimsOfficers for their home market (D36). Claimants get 403.

| GET | `/reports/performance?market=&from=&to=` | **Historical performance (D35):** `officers[]` (every active officer in scope, zeros included) with `approvals`, `rejections`, `settlements`, `decisions`, `meanDaysToDecision`, `medianDaysToDecision` (null if no decisions); `managerSettlements[]` (`manager`, `settlements`); `from`, `to`, `generatedAt`, `notes`. Dates are ISO 8601; values without an offset are treated as UTC; `from` must be before `to` (400 otherwise) |

**Performance semantics:**
- An action counts if it is an `Approved`, `Rejected` or `Settled` activity on a claim in the caller's markets, with `from` ≤ `occurredAt` < `to`.
- Officer counts include only actions whose `actorRole` is `ClaimsOfficer`, so manager settlements never inflate officer figures.
- Days to decision = decision `occurredAt` − claim `submittedAt`, rounded to 2 decimals.
- Counts are grouped in the database. Durations are computed in C# from the database-filtered decision rows.
- Only ids and full names are returned: no email or claimant data.

> **Officer access (D36, approved and implemented):** `ClaimsOfficer` users can call `/reports/workload` and `/reports/performance` for their home market only. Any other `?market=` returns 403, and an unknown code returns 400. `/reports/dashboard` and `/reports/exposure` (the financial reports) remain Manager-only. Claimants get 403 on every report.

**Exposure definitions (D24):**

| Field | Definition |
|---|---|
| `openClaimedExposure` | Sum of `ClaimedAmount` for `Submitted`, `UnderReview` and `PendingInformation` claims |
| `approvedUnpaidLiability` | Sum of `ApprovedAmount` for `Approved` claims awaiting settlement |
| `combinedIndicativeOutstandingExposure` | `openClaimedExposure + approvedUnpaidLiability`. The two never overlap, because a claim is in exactly one status |

`Settled`, `Rejected` and `Withdrawn` claims are excluded. Every figure is per market **and** currency, as a decimal string formatted to that currency's precision, and computed with EF Core LINQ aggregates (§6.3.2).

> **Labelling rule:** claimed exposure is an *indicative* figure based on amounts claimants requested. It is **not** an actuarial reserve, a provision, or a confirmed financial obligation. API docs and UI labels must not describe it as one.

```json
{
  "markets": ["SG", "MY"],
  "outstandingClaims": 37,
  "statusDistribution": { "Submitted": 9, "UnderReview": 14, "PendingInformation": 6, "Approved": 8, "Rejected": 3, "Settled": 20, "Withdrawn": 2 },
  "exposure": [
    { "market": "SG", "currencyCode": "SGD", "openClaimedExposure": "182400.00", "approvedUnpaidLiability": "36100.00", "combinedIndicativeOutstandingExposure": "218500.00" },
    { "market": "MY", "currencyCode": "MYR", "openClaimedExposure": "95210.50",  "approvedUnpaidLiability": "12000.00", "combinedIndicativeOutstandingExposure": "107210.50" }
  ]
}
```

Exposure is aggregated per market and currency and **never** summed across currencies. There's no foreign-exchange conversion in the MVP (D11).

### 8.4 Frontend integration rules (D28): applied in milestone 4

The milestone 0.5 UI prototype uses temporary mock interfaces. When it's connected to the API in milestone 4:
- **IDs are backend GUIDs.** The mock's string keys, such as `'claimant.sg'`, are discarded.
- **Claim shape follows §8.2**: `market: {code, name}`, `assignedOfficer: {id, fullName}` (staff view only), and **`version`**, which every state-changing command must send back.
- **Activities come from the separate endpoint above.** They are not embedded in the claim, and the frontend does no redaction of its own.
- **Seed data and report figures come from the backend.** For example, the HK and AU exposure differs from the mock because the backend seeds 24 claims, not 20.
- **The UI design is not changed by integration.** Only the data layer is replaced.

---

### 8.5 Frontend session and token storage (D37)

| Aspect | MVP implementation | Trade-off / production recommendation |
|---|---|---|
| Storage | Access token + `expiresAt` in **`sessionStorage`**. The user profile is always re-fetched from `/api/auth/me` | Survives a reload but not closing the tab, and isn't shared across tabs. **Readable by any script on the page (XSS)**. Production should use an HttpOnly, Secure, SameSite cookie or a backend-for-frontend |
| Sending | A functional `HttpInterceptor` adds `Authorization: Bearer …` to calls to `environment.apiBaseUrl` only | Tokens are never sent to other origins |
| Expiry | A timer signs the user out at `expiresAt`. Any 401 (except from login) clears the session and redirects to `/login?reason=expired` | No refresh tokens: the user signs in again after 60 minutes |
| Restore | An app initializer calls `/api/auth/me` before routing. An invalid, expired or revoked token, or an unreachable API, starts the app signed out | |
| Guards | `roleGuard`/`guestGuard` control navigation only. **The backend enforces every permission** | |
| Secrets | No passwords, keys or tokens in source. Demo account *emails* are shown on the login page; the password is local configuration | |

This is **not production-grade authentication**. It is a local MVP design.

## 9. Integration events (Kafka-ready)

**Topic:** `claims.lifecycle.v1` · **Key:** `claimId`, so all events for one claim go to the same partition and are stored in the order they were published (see §9.1 for limits on same-timestamp events) · **Delivery:** at least once, so consumers dedupe on `eventId`.

**Envelope:**

```json
{
  "eventId": "uuid", "eventType": "ClaimDecisionMade", "schemaVersion": 1,
  "occurredAt": "2026-11-27T04:00:00Z",
  "market": "SG", "claimId": "uuid", "claimNumber": "SG-2026-7K3M9QXD",
  "actor": { "userId": "uuid", "role": "ClaimsOfficer" },
  "data": { }
}
```

`market` sits in the envelope so consumers (and a future per-market topic or partition strategy) can route without parsing `data`.

| Event | Raised when | `data` |
|---|---|---|
| `ClaimSubmitted` | Claimant submits | `claimType, policyNumber, claimedAmount, currencyCode, incidentDate` |
| `ClaimAssigned` | Assign / reassign | `officerId, previousOfficerId?` |
| `ClaimStatusChanged` | **Every** status transition | `fromStatus, toStatus` |
| `ClaimDecisionMade` | Approve or reject | `decision (Approved\|Rejected), approvedAmount?, currencyCode, decisionExplanation?`. **Never** internal notes (D21) |

Monetary values are serialised as **decimal strings** with `currencyCode` (`"4200.50"`), formatted to the currency's precision (§6.3), so no precision is lost in transit. An approval therefore emits both `ClaimStatusChanged`, which state-tracking consumers need, and `ClaimDecisionMade`, which finance and notification consumers need.

**Flow (implemented):**
1. The `Claim` aggregate raises domain events.
2. `AppDbContext.SaveChanges` maps them to `OutboxMessages` in the **same transaction** as the claim and its activities. A failed save detaches the staged rows (D32). Seeded history raises no events. Submission raises `ClaimSubmitted` only (D33).
3. `OutboxDispatcher` (when enabled) runs `OutboxProcessor` each poll: up to `BatchSize` unpublished rows, ordered by `OccurredAt, Id`. Each is published through `IIntegrationEventPublisher`, then `ProcessedAt` is saved.
   - On failure, `Attempts` and a truncated `LastError` (exception type and message, never the payload) are saved, and the pass stops.
   - The next poll waits `PollIntervalSeconds × 2^failures`, capped at `MaxBackoffSeconds` (default 5 s → 300 s).
4. `KafkaIntegrationEventPublisher` produces to `Messaging:Kafka:Topic` (default `claims.lifecycle.v1`): key = `claimId`; value = the stored envelope; headers `eventId`, `eventType`, `schemaVersion`. It waits for the delivery report (`acks=all`, idempotent producer, `MessageTimeoutMs`).

**Configuration** (`Messaging` section; broker credentials only via user-secrets or environment `Messaging:Kafka:Settings:*`):

| Setting | Default | Meaning |
|---|---|---|
| `Provider` | `None` | `None`: nothing published; events retained. `Kafka`: registers the Kafka publisher |
| `Dispatcher:Enabled` | `false` | Starts the background dispatcher (requires `Provider=Kafka`) |
| `Dispatcher:BatchSize` / `PollIntervalSeconds` / `MaxBackoffSeconds` | 50 / 5 / 300 | Bounded batches and retry backoff |
| `Kafka:BootstrapServers` / `Topic` / `MessageTimeoutMs` | `localhost:9092` / `claims.lifecycle.v1` / 10000 | Broker connection |

The startup log states explicitly whether dispatch is enabled or disabled.

### 9.1 Delivery guarantees and failure handling

| Property | Behaviour |
|---|---|
| **Atomicity** | Event rows commit or roll back with the claim change. No event is published for an uncommitted change, and no committed change lacks its event row |
| **Delivery** | **At-least-once. Not exactly-once.** `ProcessedAt` is set only after the broker acknowledges. A crash or failure between acknowledgement and the `ProcessedAt` save republishes that event on the next pass. The idempotent producer removes duplicates caused by the producer's own retries, but not duplicates caused by an outbox re-send |
| **Consumer idempotency** | Every message carries `eventId` (in the envelope and as a header), equal to the outbox row id. Consumers should record processed `eventId`s (a unique key or processed-events table) and skip repeats |
| **Ordering** | **Best effort, not a strict guarantee.** Rows are published ordered by `occurredAt`, then `Id`, and a pass stops at the first failure, so a row is never published before an *earlier-ordered* row that failed. Kafka keeps each partition (key = `claimId`) in the order it received the events. **Limits:**<br>• events raised by one action share `occurredAt` and are ordered by random GUID, so for example `ClaimStatusChanged` vs `ClaimAssigned` from one assignment may arrive in either order;<br>• timestamps have the clock's resolution, so two actions on one claim within the same instant also fall back to GUID order;<br>• the dispatcher was not verified against a real broker.<br>Consumers should use `eventType` and `data.fromStatus`/`toStatus` rather than relying on arrival order within an action. There's no ordering across claims or partitions |
| **Broker outage** | Claim operations are unaffected (they never call Kafka). Publishing fails with a timeout; rows stay pending with `Attempts`/`LastError`; retries back off up to 5 minutes; everything pending is published once the broker returns |
| **Poison message** | A row that can never be published blocks later rows (head-of-line blocking, the price of ordering). The payloads are produced by our own code, so this is mainly a broker or configuration issue. *Recommendation:* a max-attempts dead-letter flag plus alerting |
| **Shutdown** | The dispatcher loop observes the host's cancellation token and stops promptly. An in-flight publish is cancelled; its row stays pending and doesn't count as a failed attempt |
| **Concurrency** | **Single dispatcher instance assumed.** Two API instances with dispatch enabled could publish the same rows twice (still at-least-once, but more duplicates). *Recommendation:* enable dispatch on one instance only, or claim rows with a lease column (`LockedUntil`) |
| **Logging** | Event id and type only. Payloads (policy numbers, amounts, explanations) are never logged |

**Verification status:** the publisher boundary, retries, backoff, cancellation, the hosted dispatcher, and the real Kafka client against an **unreachable** broker are covered by automated tests. **Delivery to a running Kafka broker has not been verified**, because no broker or Docker was available in the development environment.

---

## 10. Solution structure

> **Endpoint placement (D29, approved):** the Claims HTTP endpoints live in `ClaimsPlatform.Api/Endpoints/ClaimsEndpoints.cs`. The Claims module (Domain, Application, Persistence, Contracts) has no ASP.NET Core reference. Identity keeps its own endpoints.

```
ClaimsPlatform.sln                       # at repo root; references backend/src and tests
global.json                              # pins .NET SDK 10.0.404 (D20)
CLAUDE.md                                # AI development instructions for this repo
README.md
backend/
  src/
    ClaimsPlatform.Api/                  # Program.cs, auth, policies, Swagger, ProblemDetails
    ClaimsPlatform.SharedKernel/         # MarketDefinition, IMarketCatalog, MarketAccessScope,
                                         # ICurrentUser, Roles, DomainEvent, Money validation
    ClaimsPlatform.Infrastructure/       # AppDbContext, Migrations, Seed, Outbox, Messaging publishers
    Modules/
      ClaimsPlatform.Modules.Identity/   # Domain/ Application/ Endpoints/
      ClaimsPlatform.Modules.Claims/     # Domain/ Application/ Persistence/ Endpoints/ Contracts/
      ClaimsPlatform.Modules.Reporting/  # Application/ (queries) Endpoints/
tests/
  ClaimsPlatform.Claims.Tests/           # state machine, money and market rules
  ClaimsPlatform.Api.Tests/              # WebApplicationFactory + in-memory SQLite: authz, market scoping
frontend/
  claims-web/                            # Angular: interceptor, role guards, market selector
                                         # (Angular unit specs stay co-located, per Angular convention)
docs/
  ARCHITECTURE.md
journal/
  AI_WORKING_JOURNAL.md                  # author-maintained decision log
```

---

## 11. Business rules and edge cases

**Money (§6.3)**
- Amounts are sent as decimal strings, never JSON numbers.
- `claimedAmount > 0`.
- `0 < approvedAmount ≤ claimedAmount`.
- Decimal scale ≤ the market's `CurrencyDecimals`. No currency is assumed to have 2 decimal places.
- Currency is never accepted from the client.
- Exposure is aggregated per market and currency. There's no foreign-exchange conversion.

**Dates**
- `incidentDate` can't be in the future, evaluated in the market's time zone.

**Market**
- Unsupported code → 400.
- Unauthorised code → 403.
- Inactive market → no new claims or users.
- Officer and claim markets must match.
- Changing a user's market doesn't move their existing claims.

**Authorization**
- Out-of-scope claim → 404.
- Only the assignee may decide.
- Claimants never receive `Internal` activities, internal notes, assignment history or staff identities. This is enforced in backend queries and response mapping (D21, §6.2).

**Authentication (D27)**
- Login responses don't reveal whether an email exists, through either content or a hash-verification cost difference.
- Login is rate-limited per client IP (429 with `Retry-After`).
- Behind a reverse proxy, forwarded headers must be configured, or all clients would share one IP partition. That isn't needed for local development.

**Secrets (D22)**
- No signing keys, credentials or secrets are committed.
- A missing or too-short JWT key fails startup.

**Concurrency**
- Stale `version` → 409, which stops simultaneous approve and reject.

**Lifecycle**
- Invalid transition → 409.
- No withdrawal after a decision.
- Terminal states are final.

**Audit**
- Written only by the aggregate, in the same transaction.
- No update or delete endpoints.

**Claim numbers**
- Generated by the application with a unique index, retried on collision (§6.1, D16).

**Additional information (D18)**
- Only in response to an officer's request: text only, 1–2000 chars, owning claimant only, while `PendingInformation`. Any other state → 409.
- Unprompted submissions are deferred.
- Stored as a Public `InformationProvided` activity.
- No upload endpoint exists in the MVP.

**Reporting (D24)**
- No cross-currency totals.
- Exposure is split into open claimed exposure, approved unpaid liability, and the combined indicative total.
- `Settled`, `Rejected` and `Withdrawn` claims are excluded.
- Never labelled as a reserve or confirmed obligation.
- An empty market returns zeros, not an error.

**Withdrawal**
- Owning claimant only.
- Only from `Submitted`, `UnderReview` or `PendingInformation`. Never after approval, rejection or settlement (§7.2).

---

### 11.1 Known limitations (accepted for the MVP)

| Limitation | Impact | Decision |
|---|---|---|
| **Activities written in the same save share `occurredAt`.** For example, `Approved` and `InternalNote` from one approval appear in database order, not a guaranteed order | Cosmetic, in the staff timeline only. Claimants never see the internal entry | Accepted. An activity sequence number is deferred beyond the MVP |
| **Claimant-name search uses SQLite `LIKE`**, which is case-insensitive for ASCII letters only | Names with non-ASCII characters must match case exactly | Accepted for the MVP. A database with collation support would remove it |
| **The duplicate-reference detector identifies the column from SQLite's message text** (§6.1) | Provider-specific | Accepted. Pinned by regression tests |
| **Login rate limiting is partitioned by client IP** (D27) | Behind a proxy it needs forwarded-header configuration | Accepted. Not needed locally |
| **Outbox rows are persisted, not published** (D32) | `ProcessedAt` stays NULL until milestone 5 | By design |
| **No frontend unit-test runner.** The Angular app was generated with `--skip-tests` | Frontend behaviour is verified through the production build, an HTTP contract replay and manual browser checks | Adding Vitest is a decision for the author (new dev dependencies) |
| **`/api/auth/login` returns `expiresAt` with a `+00:00` offset rather than `Z`.** It's a `DateTimeOffset` | Still unambiguous UTC; browsers parse it correctly | Accepted. The contract was not changed |
| **Claimant dashboard counts use several small paged queries** (one `totalCount` per status) | A few extra requests per page load | Accepted for the MVP. A claimant summary endpoint could replace them later |
| **Workload is a current snapshot only.** It is based on `Claims.AssignedOfficerId` and holds no history | It can't show who handled a claim in the past | By design. Historical attribution comes from `/reports/performance` (D35) |
| **Seeded performance durations are synthetic.** The seeder replays fixed time offsets, so every seeded decision takes 2.38 days | Seeded durations demonstrate the calculation only, not real performance | Documented in the response `notes` and the README |
| **Performance rows show the officer's *current* home market**, while counts come from the claims' markets | An officer who moved markets would show their new market | Accepted for the MVP. The data model has no market-move history |
| **Defect fixed in milestone 3:** milestone 2 API timestamps were serialised without `Z` (SQLite `Unspecified` kind) | Clients would have shifted times by their UTC offset | Fixed with a UTC value-converter convention. No schema or data change; regression test added |

---

## 12. Seeded demo data (fictional)

**About the data (D23):**
- All people, policies and claims are fictional, with `@demo.local` emails. Seed data is created fresh during backend implementation; nothing is reused from the removed prototype.
- **Demo password:**
  - the shared password is read from `Seed:DemoUserPassword` (user-secrets or environment variable) and is never committed (D22);
  - **only salted password hashes are stored** in `Users.PasswordHash`, using ASP.NET Core `PasswordHasher<T>` (PBKDF2);
  - if the password isn't set, seeding refuses to create users.

**Users (16):**

| User | Role | Home | Extra authorised markets |
|---|---|---|---|
| claimant.sg, **claimant2.sg** | Claimant | SG | none |
| claimant.my, claimant.hk, claimant.au, claimant.th, claimant.id | Claimant | one each | none |
| officer.sg, **officer2.sg** | ClaimsOfficer | SG | none |
| officer.my, officer.hk, officer.au, officer.th, officer.id | ClaimsOfficer | one each | none |
| manager.sea | Manager | SG | MY, TH, ID |
| manager.north | Manager | HK | AU |

Every market has at least one claimant, because a claim's market comes from its claimant (§4.4). Singapore has two claimants and two officers (D23).

**Claims (24, approved in D23). The seed must guarantee:**
- **Every status** appears in SG. Every other market has at least 3 claims across different statuses.
- **SG workload is uneven** between `officer.sg` and `officer2.sg`, so the workload report shows a real comparison.
- **Both SG claimants have claims**, so the demo (and API tests) can show that `claimant.sg` can't see `claimant2.sg`'s claims (the result is 404).
- At least two **unassigned** `Submitted` claims, at least one **reassigned** claim, and at least one claim with an **internal note**.
- **Liability amounts vary**: small, medium and large, formatted to each currency's precision. Both open claims and approved-but-unsettled claims contribute to exposure.
- **Activity trails are consistent with each claim's status.** Seeded claims replay valid transitions through the domain model rather than writing rows directly, so the audit trail is realistic.
- **Incident dates are in the past**, and submission dates are spread over recent weeks, so "oldest open claim age" has something to show.

---

## 13. Prerequisites

Checked on 2026-11-27:

| Tool | Required | Installed | Status |
|---|---|---|---|
| .NET SDK 10 | Yes | 10.0.404 (and 11.0.100) | ✔. The repo currently resolves to 11.0.100, so `global.json` is needed (D20) |
| ASP.NET Core runtime 10 | Yes | 10.0.15 | ✔ |
| EF Core CLI (`dotnet-ef`) | Yes (migrations) | 10.0.15 (global tool) | ✔ Matches EF Core 10 |
| Node.js | Yes (frontend) | v24.21.0 | ✔ Supported by Angular CLI 22 (`^24.15.0`) |
| npm | Yes (frontend) | 11.19.0 | ✔ |
| Git | Yes | 2.39.3 (Apple Git) | ✔ |
| Angular CLI | Yes (frontend) | 22.3.0, project-local devDependency of `frontend/claims-web` | ✔ Installed during milestone 0.5 at the author's request (D26: project-local and pinned, not global) |
| Docker | Only for the Kafka stretch goal | Not installed | Not needed for the MVP |

---

## 14. Implementation plan (prioritised by business value)

| # | Deliverable | Status / done when |
|---|---|---|
| 0 | Architecture and planning | ✔ Complete |
| 0.5 | Frontend UI prototype on mock data, for design approval | ✔ Complete (design approved) |
| 1 | **Backend foundation:**<br>• `global.json` (D20), solution and modules;<br>• domain model with the lifecycle (§7.2), money rules (§6.3) and reference generation with bounded retry (§6.1);<br>• EF Core + SQLite, initial migration, concurrency token;<br>• JWT auth, roles, `MarketAccessScope`, login hardening (D27);<br>• idempotent fictional seed (D23);<br>• OpenAPI/Swagger, ProblemDetails, health, CORS;<br>• tests | ✔ Implemented. Build and tests pass; awaiting the author's commit |
| 2 | **Claims workflow API:**<br>• submit, list (filters, search, paging), detail;<br>• activities (§8.2 DTO, server-side redaction);<br>• assign/reassign, request-information, respond, approve, reject, settle, withdraw;<br>• officers list;<br>• `version` checks, market filters (§4.5);<br>• **transactional outbox persistence of the four §9 events**;<br>• tests | ✔ Implemented. 167 tests pass; live lifecycle, rejection, access-control and concurrency checks passed; awaiting review |
| 3 | **Reporting module** (`ClaimsPlatform.Modules.Reporting`): dashboard (claims summary), exposure (D24), workload, **historical performance (D35)**, all with market filters; tests | ✔ Implemented. 190 tests pass; live figures and attribution reconciled independently; ready to commit |
| 4 | **Frontend integration:** the approved Angular UI connected to the API following §8.4 and §8.5 (auth interceptor, guards, real data, role-based screens, conflict handling) | ✔ Implemented and accepted. Angular production build passes; 191 backend tests pass; HTTP contract replay passed; **author's manual browser acceptance: 21/21 checks passed** (journal) |
| 5 | **Event publishing:** `OutboxDispatcher`, `OutboxProcessor`, `KafkaIntegrationEventPublisher` (D38); final README and docs | ✔ Implemented. 201 backend tests pass. Real broker delivery **not verified** (no broker available) |
| Stretch | Kafka publisher + docker-compose broker, per-market approval limits, idempotency keys | n/a |
| Deferred | `ClaimDocuments` and file uploads, unprompted claimant submissions (D18), a standalone internal-notes endpoint (D21), foreign-exchange conversion (D11) | n/a |

Every milestone includes its own tests. If time runs short, cut from the bottom. Milestones 1–3 already show the domain, security, multi-market scoping, reporting and tests.

Every milestone ends with `dotnet build` and `dotnet test` (and the Angular build and tests once the frontend exists) actually run, with the real results reported.

---

## 15. Security trade-offs, scalability and production recommendations

*Everything in this section except the first table describes **recommendations that are not implemented**.*

**Security posture (as built):**

| Area | MVP decision | Production recommendation |
|---|---|---|
| Tokens | HS256 JWT, 60 min, `sessionStorage` (§8.5) | An OIDC identity provider; HttpOnly SameSite cookies or a backend-for-frontend; refresh tokens; key rotation via a key vault |
| Secrets | user-secrets / environment variables | A secret manager (Key Vault, Secrets Manager); Kafka SASL/TLS credentials from the vault |
| Rate limiting | Per-IP fixed window on login | Forwarded headers behind a proxy; per-account lockout; a WAF |
| Data | SQLite file on disk | A managed relational database (SQL Server or PostgreSQL), encryption at rest, backups |

**Scalability:**
- **Stateless API:** the API holds no session state (JWT), so it can scale horizontally once SQLite is replaced, because SQLite is single-writer.
- **Reporting:** queries aggregate on demand. At larger scale, add indexes, read replicas, or pre-aggregated snapshots.
- **Outbox:** move to multi-instance-safe dispatch (leases or `SELECT … FOR UPDATE SKIP LOCKED` on PostgreSQL), add archival of processed rows, and add a dead-letter path.
- **Kafka:** partition by `claimId` and size the topic for consumer parallelism. A schema registry would help version the event contracts.

**Deferred features (not implemented):** document uploads; unprompted claimant submissions; a standalone internal-notes endpoint; foreign-exchange conversion; notification consumers; an activity sequence number; frontend unit tests (Vitest).
