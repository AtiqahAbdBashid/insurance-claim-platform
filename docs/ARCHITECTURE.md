# Insurance Claims Management Platform — Architecture

Status: **Approved design, pre-implementation**
Scope: 2–3 hour technical assessment prototype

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
| D7 | **State machine inside the `Claim` aggregate** | One source of truth for valid transitions; trivially unit-testable; impossible to bypass from a controller. |
| D8 | **Append-only `ClaimActivity` written in the same transaction** as the change | The audit trail can never disagree with the claim state. No update/delete paths exist. |
| D9 | **Transactional outbox + pluggable `IIntegrationEventPublisher`** | Events are persisted atomically with state changes, so nothing is lost or phantom-published. A logging publisher ships now; a Kafka producer is a drop-in implementation selected by config. No broker setup until the core is complete. |
| D10 | **`decimal(18,2)` for money; currency derived from market** | Avoids binary floating-point error. Client never chooses currency, so it can't mismatch the market. |
| D11 | **No cross-currency totals** | Without FX rates, summing SGD and IDR is meaningless. Exposure is always reported per market/currency. |
| D12 | **Single `AppDbContext`, per-module EF configurations** | Pragmatic for one SQLite file. Module ownership is preserved through configuration classes and public module interfaces. |
| D13 | **No MediatR / generic repositories** | Application services on EF Core are sufficient and keep the code readable in the time available. |
| D14 | **Teams replaced by market scope** | A Manager's "team" is the officers in their authorised markets. Avoids a Team entity that adds no rule in this scope. |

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
│  Infrastructure: AppDbContext, migrations, seeding, OutboxDispatcher      │
└───────────────────────────────────────────────────────────────────────────┘
```

Module communication is via public interfaces only (e.g. Claims → `IUserDirectory.GetActiveOfficer(id)`).

---

## 4. Multi-market design

### 4.1 Principles

1. **Market definitions live in configuration** (`appsettings.json → Markets`) and are upserted into a `Markets` reference table at startup. The table gives foreign-key integrity; config is the source of truth.
2. **No `if (market == "SG")` anywhere.** Anything that varies per market — currency, currency minor units, time zone, claim-number prefix, active flag — is a property of `MarketDefinition`. Future market-specific rules (e.g. approval thresholds, max claim age) are added as new properties on that definition, read generically.
3. **All market validation goes through `IMarketCatalog`** (`IsSupported(code)`, `Get(code)`, `GetActive()`), so validators, seeding and authorization share one definition.
4. **Market access is a server-side scope**, computed once per request and applied to every claim/reporting query.

### 4.2 Configuration

```json
"Markets": [
  { "Code": "SG", "Name": "Singapore",  "Currency": "SGD", "CurrencyDecimals": 2, "TimeZone": "Asia/Singapore",   "IsActive": true },
  { "Code": "MY", "Name": "Malaysia",   "Currency": "MYR", "CurrencyDecimals": 2, "TimeZone": "Asia/Kuala_Lumpur", "IsActive": true },
  { "Code": "HK", "Name": "Hong Kong",  "Currency": "HKD", "CurrencyDecimals": 2, "TimeZone": "Asia/Hong_Kong",   "IsActive": true },
  { "Code": "AU", "Name": "Australia",  "Currency": "AUD", "CurrencyDecimals": 2, "TimeZone": "Australia/Sydney", "IsActive": true },
  { "Code": "TH", "Name": "Thailand",   "Currency": "THB", "CurrencyDecimals": 2, "TimeZone": "Asia/Bangkok",     "IsActive": true },
  { "Code": "ID", "Name": "Indonesia",  "Currency": "IDR", "CurrencyDecimals": 2, "TimeZone": "Asia/Jakarta",     "IsActive": true }
]
```

**Adding a market** = add one config entry → restart → seeded into `Markets` → immediately valid for users, claims and reports. No migration, no code change.
**Retiring a market** = `IsActive: false` → no new claims or users; existing claims stay readable and reportable.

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
| `Claim` | Claims | Aggregate root: lifecycle, amounts, assignment, `Version` |
| `ClaimActivity` | Claims | Append-only; `Visibility` = `Public` or `Internal` |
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
                  ClaimNumber TEXT UNIQUE,           -- {MarketCode}-{yyyy}-{seq:000000}
                  ClaimantId GUID FK→Users,
                  ClaimType TEXT,                    -- Motor | Property
                  MarketCode TEXT(2) FK→Markets,
                  CurrencyCode TEXT(3),              -- snapshot from market at submission
                  PolicyNumber TEXT, IncidentDate DATE, Description TEXT,
                  ClaimedAmount  DECIMAL(18,2),
                  ApprovedAmount DECIMAL(18,2) NULL,
                  Status TEXT,
                  AssignedOfficerId GUID NULL FK→Users,
                  DecisionReason TEXT NULL,
                  SubmittedAt, UpdatedAt, DecidedAt NULL, SettledAt NULL,
                  Version INTEGER)                   -- optimistic concurrency token
  IX (MarketCode, Status) · IX (AssignedOfficerId, Status) · IX (ClaimantId)

ClaimActivities  (Id GUID PK, ClaimId FK→Claims, ActorUserId FK→Users, ActorRole TEXT,
                  Action TEXT, FromStatus NULL, ToStatus NULL, Notes NULL,
                  Visibility TEXT, OccurredAt)
  IX (ClaimId, OccurredAt)

OutboxMessages   (Id GUID PK, EventType TEXT, MarketCode TEXT(2), AggregateId GUID,
                  Payload TEXT /*JSON*/, OccurredAt, ProcessedAt NULL,
                  Attempts INT, LastError NULL)
  IX (ProcessedAt, OccurredAt)
```

**Notes**
- Enums are stored as strings (readable, safe to reorder).
- All timestamps are stored in UTC. The market `TimeZone` is used only for display and date validation.
- `CurrencyCode` is snapshotted on the claim so historical claims are unaffected if market config changes.
- **SQLite and `decimal`:** EF Core stores `decimal` as TEXT on SQLite, which keeps exact values but means SQLite can't `SUM`/`ORDER BY` them. Reporting filters in SQL (market, status) and aggregates amounts in memory. That's acceptable at prototype scale, and the code is unchanged when moving to SQL Server or PostgreSQL, where `HasPrecision(18,2)` maps natively.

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
| UnderReview, PendingInformation | Reassign | *unchanged* | Manager | Same as Assign; audit records previous officer |
| UnderReview | RequestInformation | PendingInformation | Assigned officer | Message required |
| PendingInformation | Respond | UnderReview | Owning claimant | Message required |
| UnderReview | Approve | Approved | Assigned officer | `0 < approved ≤ claimed`; scale ≤ `CurrencyDecimals` |
| UnderReview | Reject | Rejected | Assigned officer | Reason required |
| Approved | Settle | Settled | Assigned officer or Manager | none |
| Submitted, UnderReview, PendingInformation | Withdraw | Withdrawn | Owning claimant | none |

Any other transition → `InvalidClaimTransitionException` → **409 Conflict**.

**Outstanding** = `Submitted`, `UnderReview`, `PendingInformation`, `Approved` (not yet settled).

---

## 8. API contracts

All routes are under `/api`. Errors use RFC 7807 `ProblemDetails`. State-changing commands carry `version` and return **409** on mismatch.

### 8.1 Auth and reference data

| Method | Route | Roles | Response |
|---|---|---|---|
| POST | `/auth/login` | Anonymous | `{ accessToken, expiresAt, user }` |
| GET | `/auth/me` | Any | `{ id, fullName, role, marketCode, authorisedMarkets[] }` |
| GET | `/markets` | Any | Active markets: `[{ code, name, currencyCode, currencyDecimals }]` |
| GET | `/users/officers?market=` | Manager | Active officers in an authorised market |

JWT claims: `sub`, `role`, `market` (home), `markets` (authorised, multi-valued). Tokens last 60 minutes. Each request re-checks `IsActive` and the authorised markets against the database, so a token can't outlast a revoked market grant.

### 8.2 Claims

| Method | Route | Roles | Body / Query |
|---|---|---|---|
| POST | `/claims` | Claimant | `{ claimType, policyNumber, incidentDate, description, claimedAmount }`. **No market or currency field.** |
| GET | `/claims` | Any (scoped) | `?market=&status=&claimType=&assignedTo=&page=&pageSize=` |
| GET | `/claims/{id}` | Any (scoped) | |
| GET | `/claims/{id}/activities` | Any (scoped; claimants see `Public` only) | |
| POST | `/claims/{id}/assign` | Manager, ClaimsOfficer (self) | `{ officerId, version }` |
| POST | `/claims/{id}/request-information` | ClaimsOfficer | `{ message, version }` |
| POST | `/claims/{id}/respond` | Claimant | `{ message, version }` |
| POST | `/claims/{id}/approve` | ClaimsOfficer | `{ approvedAmount, notes, version }` |
| POST | `/claims/{id}/reject` | ClaimsOfficer | `{ reason, version }` |
| POST | `/claims/{id}/withdraw` | Claimant | `{ version }` |
| POST | `/claims/{id}/settle` | ClaimsOfficer, Manager | `{ version }` |

Example claim response:

```json
{
  "id": "…", "claimNumber": "SG-2026-000123", "claimType": "Motor",
  "market": { "code": "SG", "name": "Singapore" },
  "currencyCode": "SGD", "claimedAmount": 4200.00, "approvedAmount": null,
  "status": "UnderReview", "assignedOfficer": { "id": "…", "fullName": "…" },
  "incidentDate": "2026-11-20", "submittedAt": "2026-11-21T02:14:00Z", "version": 3
}
```

### 8.3 Reporting (Manager only; all honour the market filter rules in §4.5)

| Method | Route | Returns |
|---|---|---|
| GET | `/reports/dashboard?market=` | Outstanding count, status distribution, exposure per market/currency |
| GET | `/reports/workload?market=` | Per officer: open count by status, oldest open claim age |
| GET | `/reports/exposure?market=` | Per market/currency: outstanding claimed total, approved-unsettled total |

```json
{
  "markets": ["SG", "MY"],
  "outstandingClaims": 37,
  "statusDistribution": { "Submitted": 9, "UnderReview": 14, "PendingInformation": 6, "Approved": 8, "Rejected": 3, "Settled": 20, "Withdrawn": 2 },
  "exposure": [
    { "market": "SG", "currencyCode": "SGD", "openClaimedTotal": 182400.00, "approvedUnsettledTotal": 36100.00 },
    { "market": "MY", "currencyCode": "MYR", "openClaimedTotal": 95210.50,  "approvedUnsettledTotal": 12000.00 }
  ]
}
```

Exposure is **never** summed across markets with different currencies (D11).

---

## 9. Integration events (Kafka-ready)

**Topic:** `claims.lifecycle.v1` · **Key:** `claimId`, which keeps events for one claim in order · **Delivery:** at least once, so consumers dedupe on `eventId`.

**Envelope:**

```json
{
  "eventId": "uuid", "eventType": "ClaimDecisionMade", "schemaVersion": 1,
  "occurredAt": "2026-11-27T04:00:00Z",
  "market": "SG", "claimId": "uuid", "claimNumber": "SG-2026-000123",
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
| `ClaimDecisionMade` | Approve or reject | `decision (Approved\|Rejected), approvedAmount?, currencyCode, reason?` |

Monetary values are serialised as **strings** (`"4200.00"`) so no precision is lost in transit. An approval therefore emits both `ClaimStatusChanged`, which state-tracking consumers need, and `ClaimDecisionMade`, which finance and notification consumers need.

**Flow:**
1. The aggregate raises domain events.
2. `SaveChanges` maps them to `OutboxMessages` in the same transaction.
3. `OutboxDispatcher` (a `BackgroundService`) polls unprocessed rows and calls `IIntegrationEventPublisher`, then marks them processed or increments `Attempts`.

**Publishers** (selected with `Messaging:Provider`):
- `Logging` is the default. It writes the event to the structured log.
- `Kafka` comes later. It will be a `Confluent.Kafka` implementation of the same interface, with no change to domain or application code.

---

## 10. Solution structure

```
ClaimsPlatform.sln                       # at repo root; references backend/src and tests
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

**Money**
- `claimedAmount > 0`.
- `0 < approvedAmount ≤ claimedAmount`.
- Decimal scale ≤ the market's `CurrencyDecimals`.
- Currency is never accepted from the client.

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
- Claimants never see `Internal` activities.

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
- Unique index. The sequence is per market per year, generated inside the transaction.

**Reporting**
- No cross-currency totals.
- An empty market returns zeros, not an error.

---

## 12. Seeded demo data (fictional)

All users are fictional (`@demo.local`), and the shared demo password is documented in the README for local use only.

| User | Role | Home | Extra authorised markets |
|---|---|---|---|
| claimant.sg / claimant.my / claimant.au | Claimant | SG / MY / AU | none |
| officer.sg / officer.my / officer.hk / officer.au / officer.th / officer.id | ClaimsOfficer | one each | none |
| manager.sea | Manager | SG | MY, TH, ID |
| manager.north | Manager | HK | AU |

Sample claims will cover every status in several markets, so the dashboards aren't empty.

---

## 13. Prerequisites

| Tool | Required | Status on dev machine |
|---|---|---|
| .NET 10 SDK | Yes | **Not installed** |
| `dotnet-ef` global tool | Yes (migrations) | Not installed |
| Node.js (Angular-supported LTS or current) | Yes | v24.21.0 ✔ |
| Angular CLI | Yes | Not installed |
| Docker | Only for the later Kafka stretch | Not installed (not needed now) |

---

## 14. Implementation plan (prioritised by business value)

| # | Budget | Deliverable | Done when |
|---|---|---|---|
| 0 | n/a | SDK installed and verified (§13) | `dotnet --list-sdks` shows 10.x |
| 1 | 20 min | Solution scaffold, `AppDbContext`, market config + catalog, seed, JWT, Swagger with bearer | Log in via Swagger; `/markets` returns 6 |
| 2 | 45 min | Claim aggregate, state machine, activity log, claim endpoints, `MarketAccessScope` | Full lifecycle works in Swagger; cross-market access blocked |
| 3 | 20 min | xUnit: transition theory tests, money/market rules, API tests for 403/404/409 | `dotnet test` green |
| 4 | 50 min | Angular: login, claimant submit/list/detail + timeline, officer queue + actions | Claimant → officer flow works in the browser |
| 5 | 20 min | Reporting endpoints + Manager dashboard with market selector | Metrics change with the market filter |
| 6 | 15 min | Outbox + four event contracts + logging publisher; README | Events appear in the log after each action |
| Stretch | n/a | Kafka publisher + docker-compose broker, per-market approval limits, idempotency keys | n/a |

If time runs short, cut from the bottom. Items 1–3 alone already show the domain, security, multi-market scoping and tests.
