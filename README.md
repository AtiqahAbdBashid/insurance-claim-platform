# Insurance Claims Management Platform

A full-stack prototype for managing motor and property insurance claims across six demo APAC markets (SG, MY, HK, AU, TH, ID).

**The business problem:**
- **Claimants** need to submit and track claims.
- **Claims officers** need to assess, request information, approve or reject, and settle claims in their market.
- **Managers** need to assign work and see team workload, historical performance and outstanding liability exposure, per market and currency.

> **Status:** all milestones (0–5) implemented. Built as a 2–3 hour technical assessment. All data is fictional.
> Design decisions D1–D38 are in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md). The AI-assisted process is recorded in [journal/AI_WORKING_JOURNAL.md](journal/AI_WORKING_JOURNAL.md).

## What is implemented

| Area | Functionality |
|---|---|
| **Authentication** | JWT login, `/me`, three roles (Claimant, ClaimsOfficer, Manager), server-side role policies and market scoping, PBKDF2 password hashes, login rate limiting, protection against account enumeration |
| **Claims** | Submit (identity, market and currency taken from the account) · paginated list with filters and search · details · audit timeline · assign/reassign · request information/respond · approve/reject (claimant-facing explanation kept separate from internal notes) · settle · withdraw. Lifecycle rules live in the domain; optimistic concurrency uses `version` (409 on conflict) |
| **Confidentiality** | Claimants never receive internal notes, assignment history or staff identities. This is filtered on the server |
| **Money** | `decimal` in C#; decimal strings in JSON; precision per currency; exact aggregation through EF Core; currencies are never combined |
| **Reporting** | Claims summary, indicative liability exposure (per market and currency), current workload snapshot, and historical performance from the audit trail. Managers see their authorised markets; officers see workload and performance for their home market |
| **Events** | A transactional outbox (claim, audit entries and events saved together) and an optional background dispatcher publishing to **Kafka** (`claims.lifecycle.v1`, key = claimId), with at-least-once delivery |
| **Frontend** | An Angular app with claimant and staff portals, real authentication, role-based navigation, loading/empty/error states, and conflict handling |

## Technology stack (pinned)

| Layer | Technology |
|---|---|
| Backend | ASP.NET Core Web API on .NET SDK **10.0.404** (`global.json`, `rollForward: latestPatch`), C#, minimal APIs |
| Persistence | EF Core **10.0.15** with SQLite (single file, migrations) |
| Messaging | Confluent.Kafka **2.16.0** (native client for macOS ARM64/x64, Linux and Windows is bundled). Optional |
| API docs | OpenAPI (`Microsoft.AspNetCore.OpenApi` 10.0.15) + Swagger UI (`Swashbuckle.AspNetCore.SwaggerUI` 11.0.1) |
| Tests | xUnit 2.9.3, `Microsoft.AspNetCore.Mvc.Testing` 10.0.15 |
| Frontend | Angular **22.3.0** (CLI pinned as a project devDependency), TypeScript 6.0.3. Every npm dependency is pinned exactly |

## Prerequisites

| Tool | Version | Notes |
|---|---|---|
| .NET SDK | 10.0.4xx | `dotnet --version` inside the repo must print 10.0.4xx |
| Node.js / npm | 24.x / 11.x | Angular 22 requires Node ^24.15 |
| EF Core CLI | 10.0.x | Optional, only for manual migrations: `dotnet tool install --global dotnet-ef --version 10.0.*` |
| Kafka broker | any | Optional. The app runs fully without it |

Nothing needs to be installed globally for Angular: the CLI runs from the project with `npx ng`.

## 1. Configure local secrets (once)

The JWT signing key and demo password are **never committed**. Set them with .NET user-secrets, which are stored outside the repository:

```bash
cd backend/src/ClaimsPlatform.Api
dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 48 | tr -d '\n')"
dotnet user-secrets set "Seed:DemoUserPassword" "<choose a demo password, at least 12 characters>"
cd ../../..
```

**Notes:**
- You can use environment variables instead: `Jwt__SigningKey` and `Seed__DemoUserPassword`.
- The API **refuses to start** if the key is missing or shorter than 32 bytes.
- If the demo password is missing or shorter than 12 characters, demo users are **not** created and every login returns 401. The startup log shows a warning.

## 2. Run the backend (terminal 1)

From the repository root:

```bash
# Terminal 1
dotnet restore
dotnet build
dotnet run --project backend/src/ClaimsPlatform.Api --launch-profile http
```

In Development, startup **applies the EF Core migrations** and **seeds the demo data** into `backend/src/ClaimsPlatform.Api/claims.db` (git-ignored). Seeding is idempotent.

| URL | What it is |
|---|---|
| http://localhost:5186/swagger | Interactive API docs (Development). Select **Authorize** and paste the `accessToken` from `POST /api/auth/login` |
| http://localhost:5186/openapi/v1.json | OpenAPI document |
| http://localhost:5186/health | Health check (database connectivity) |

- **Configuration values:**
  - *required, set locally:* `Jwt:SigningKey` and `Seed:DemoUserPassword`;
  - *committed, non-secret, in `appsettings*.json`:* `ConnectionStrings:Claims` (`Data Source=claims.db`), `Jwt:Issuer`/`Audience`/`AccessTokenMinutes`, the six `Markets`, `Cors:AllowedOrigins`, `Database:MigrateOnStartup` and `Seed:Enabled` (both on in Development), `RateLimiting:Login` (10 attempts per IP per 60 s by default);
  - *optional:* `Messaging:*` (see Kafka below).
- **Too many sign-ins:** more than 10 attempts within a minute from one machine return **429 Too Many Requests**. Wait a minute, or raise `RateLimiting:Login:PermitLimit` locally.
- **Reset demo data:** stop the API, delete `backend/src/ClaimsPlatform.Api/claims.db*`, and start it again. Changing the demo password after users exist does not update their hashes, so reset in that case too.
- **Manual migration** (optional): `dotnet ef database update --project backend/src/ClaimsPlatform.Infrastructure --startup-project backend/src/ClaimsPlatform.Api --connection "Data Source=backend/src/ClaimsPlatform.Api/claims.db"`

## 3. Run the frontend (terminal 2)

Keep the API running in terminal 1. In a **second** terminal, from the repository root:

```bash
# Terminal 2
cd frontend/claims-web
npm ci
npx ng serve        # http://localhost:4200
```

- The app calls the API at `src/environments/environment.ts` → `http://localhost:5186`. CORS allows `localhost:4200` and `127.0.0.1:4200` in Development.
- **Production build:** `npx ng build` (output in `frontend/claims-web/dist/`, git-ignored).

## Demo accounts (fictional)

All 16 accounts use the demo password you configured. The login page lists three of them.

| Account | Role | Market access |
|---|---|---|
| `claimant.sg@demo.local`, `claimant2.sg@demo.local` | Claimant | Own claims only (SG) |
| `claimant.my@demo.local`, `claimant.hk@demo.local`, `claimant.au@demo.local`, `claimant.th@demo.local`, `claimant.id@demo.local` | Claimant | Own claims only (MY, HK, AU, TH, ID) |
| `officer.sg@demo.local`, `officer2.sg@demo.local` | Claims officer | SG claims; SG workload and performance |
| `officer.my@demo.local`, `officer.hk@demo.local`, `officer.au@demo.local`, `officer.th@demo.local`, `officer.id@demo.local` | Claims officer | Their home market |
| `manager.sea@demo.local` | Manager | SG, MY, TH, ID (all reports and assignment) |
| `manager.north@demo.local` | Manager | HK, AU |

## Recommended demonstration (about 10 minutes)

1. **Claimant** (`claimant.sg`): submit a claim, for example amount `1250.50`. Note that the currency comes from the account, and open the claim's details.
2. **Officer** (`officer.sg`): find the claim in **Claims queue** (search by reference), choose **Assign to me**, and **Request info**.
3. **Claimant:** respond on the claim page. The timeline shows "You" and "Claims team" only.
4. **Officer:** **Approve** with an explanation and an internal note, then **Mark as settled**. The claimant sees the decision and "Paid", but never the internal note.
5. **Manager** (`manager.sea`):
   - **Dashboard:** switch the market filter, and note that exposure is shown per currency, with the disclaimer.
   - **Workload & performance:** the current snapshot vs history; assign an unassigned claim.
6. **Conflict handling:** open the same claim in two tabs, act in one, then the other. You get a conflict message and the latest state is reloaded.
7. **Security:** sign out; try `/staff` as a claimant (you're redirected); `manager.north` can't see SG claims.

## API overview

All routes are under `/api`; Swagger has full schemas.

| Endpoint | Roles |
|---|---|
| `POST /auth/login` · `GET /auth/me` · `GET /markets` | Anonymous (login) / signed in |
| `POST /claims` | Claimant |
| `GET /claims`, `GET /claims/{id}`, `GET /claims/{id}/activities` | Any, scoped (own claims or authorised markets) |
| `POST /claims/{id}/assign` | Manager (assign/reassign), ClaimsOfficer (self, unassigned only) |
| `POST /claims/{id}/request-information` · `/approve` · `/reject` | ClaimsOfficer (assignee) |
| `POST /claims/{id}/respond` · `/withdraw` | Claimant (owner) |
| `POST /claims/{id}/settle` | ClaimsOfficer (assignee) or Manager |
| `GET /users/officers` | Manager |
| `GET /reports/dashboard` · `/reports/exposure` | Manager |
| `GET /reports/workload` · `/reports/performance?from=&to=` | Manager (authorised markets), ClaimsOfficer (home market) |

- **Commands** require the claim's current `version`.
- **Amounts** are decimal strings, for example `"3200.50"`.
- **Errors** are RFC 7807 ProblemDetails: 400 validation, 401 unauthenticated, 403 forbidden, 404 not found or outside your scope, 409 conflict, 429 rate-limited.
- **Exposure figures are indicative:** they are not an actuarial reserve or a confirmed obligation.
- **Seeded performance durations are synthetic.**

## Automated tests

```bash
dotnet test          # from the repository root
```

**201 tests:**
- **117 domain tests:** the lifecycle matrix, money and precision rules, events.
- **84 integration tests:** the real API over throwaway SQLite files with secrets generated per run. They cover auth, access control, workflows, concurrency, audit/outbox atomicity, reporting reconciliation and outbox publishing.

They never touch your `claims.db`.

The Angular app has **no unit-test runner** (generated with `--skip-tests`). It is verified by the production build, an HTTP contract replay, and the author's manual acceptance checklist (21/21, recorded in the journal).

## Asynchronous events and Kafka (optional)

Every claim change writes integration events (`ClaimSubmitted`, `ClaimAssigned`, `ClaimStatusChanged`, `ClaimDecisionMade`) to `OutboxMessages` **in the same transaction**.

**Publishing is off by default** (`Messaging:Provider = None`):
- the app runs without Kafka;
- events stay in the outbox (`ProcessedAt = NULL`);
- the startup log says so explicitly.

To publish to a local broker:

```bash
cd backend/src/ClaimsPlatform.Api
dotnet user-secrets set "Messaging:Provider" "Kafka"
dotnet user-secrets set "Messaging:Dispatcher:Enabled" "true"
dotnet user-secrets set "Messaging:Kafka:BootstrapServers" "localhost:9092"
# Broker credentials, if any, go in user-secrets/env as librdkafka settings, e.g.:
# dotnet user-secrets set "Messaging:Kafka:Settings:sasl.username" "<user>"
```

A local single-node broker, if you have Docker, would be for example `docker run -d -p 9092:9092 apache/kafka:latest`. This was **not verified in this project's environment**, which had no Docker or broker.

**Delivery behaviour:**
- **At-least-once.** An event is marked processed only after the broker acknowledges it. If Kafka is down, claims still succeed, events stay pending, and the dispatcher retries with capped exponential backoff (up to 300 s).
- **Duplicates are possible.** Consumers must de-duplicate on `eventId`.
- **Ordering is best effort:** events are published oldest first, and each claim's events share a Kafka partition (key = claimId). Events raised by the *same* action share a timestamp, so their relative order isn't guaranteed. Exactly-once delivery and strict ordering are **not** claimed.
- **A single dispatcher instance is assumed.**
- See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) §9.1.

## Assessment requirements coverage

| Requirement | Implemented as | Documented limitation |
|---|---|---|
| Claimants submit and track motor/property claims | Claimant portal; `POST/GET /api/claims`; status timeline | Text-only information responses; no document uploads (deferred) |
| Officers review, assess, assign, approve or reject | Queue with filters and search, self-assignment, assessment page, lifecycle enforced in the domain | — |
| Managers see team workload and outstanding liability exposure | `/reports/dashboard`, `/exposure`, `/workload`, `/performance`; manager assign/reassign | Exposure is indicative; seeded performance durations are synthetic |
| Modular monolith with clean separation | Identity, Claims and Reporting modules + SharedKernel + Infrastructure; domain free of HTTP | Single shared `DbContext` (D12) |
| REST for synchronous operations; OpenAPI | Minimal APIs, ProblemDetails, Swagger UI | — |
| Kafka event contracts for asynchronous operations | Four contracts, transactional outbox, background dispatcher, Kafka publisher | Real broker delivery not verified; single dispatcher; head-of-line blocking; best-effort ordering |
| Role-based authorisation | Server-side policies, market scoping, ownership/assignee checks | `sessionStorage` tokens (MVP) |
| Claim activity/audit history | Append-only `ClaimActivities`, atomic with each change, redacted for claimants | Same-timestamp ordering of activities |
| Six APAC markets | Configuration-driven markets; per-market currency and precision | — |
| Appropriate decimal types | `decimal`, decimal strings, exact EF Core sums, per-currency precision | — |
| SQLite, EF Core, xUnit, Angular + TypeScript | As built; 201 backend tests | SQLite limits; no automated frontend tests |

## Known limitations and deferred features

**Known limitations** (details in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) §11.1 and §15):
- Real Kafka delivery was **not verified against a running broker** (none was available). The publisher was exercised against an unreachable broker and through a fake-publisher test boundary.
- Single dispatcher instance; a failing event blocks later ones until it succeeds (this preserves order).
- `sessionStorage` token storage (an MVP trade-off, not production-grade); no refresh tokens.
- SQLite: single file, ASCII-only case-insensitive name search.
- Activities saved in the same action share a timestamp.
- Login rate limiting is per IP (needs forwarded headers behind a proxy).
- No frontend unit tests.

**Deferred:** document uploads, unprompted claimant submissions, a standalone internal-notes endpoint, foreign-exchange conversion, notification consumers.

## Repository layout

| Path | Contents |
|---|---|
| `backend/src/ClaimsPlatform.Api` | Host: endpoints (claims, reporting), ProblemDetails, OpenAPI, CORS |
| `backend/src/ClaimsPlatform.SharedKernel` | Markets, money rules, roles, access scope, errors |
| `backend/src/ClaimsPlatform.Infrastructure` | `AppDbContext`, migrations, seed, outbox staging, Kafka publisher and dispatcher |
| `backend/src/Modules/*` | Identity (auth, users), Claims (domain, application, contracts), Reporting (read-only queries) |
| `tests/` | `ClaimsPlatform.Claims.Tests` (domain), `ClaimsPlatform.Api.Tests` (integration) |
| `frontend/claims-web` | The Angular application |
| `docs/ARCHITECTURE.md` | Architecture, decisions D1–D38, contracts |
| `journal/AI_WORKING_JOURNAL.md` | Prompts, decisions, challenges and verification history |
| `CLAUDE.md` | Development rules for AI-assisted work |

## History

An earlier discarded prototype is preserved locally under the git tag `backend-prototype-snapshot`. Database files, build output and secrets have never been committed.
