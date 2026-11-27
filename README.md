# Insurance Claims Management Platform

A prototype claims platform for claimants, claims officers and managers across six configurable demo APAC markets (SG, MY, HK, AU, TH, ID). Built as a modular monolith.

> Status: **Milestone 4 (frontend integration) implemented, awaiting review.** The Angular app now uses the real API (authentication, claims, reporting). Previously: The backend provides authentication, the complete claim lifecycle API with audit trail, transactional outbox persistence, and manager reporting (claims summary, indicative exposure, workload). Frontend integration (milestone 4) and event publishing (milestone 5) come later, following [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) §14. The Angular app in `frontend/` is still the approved UI prototype, running on mock data.

## Repository layout

| Folder | Contents |
|---|---|
| `CLAUDE.md` | Development instructions for AI-assisted work in this repo |
| `docs/` | Architecture, requirements analysis, schema, API contracts and roadmap. See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) |
| `journal/` | `AI_WORKING_JOURNAL.md`: the author's log of AI-assisted decisions |
| `backend/src/` | ASP.NET Core (.NET 10) Web API: `ClaimsPlatform.Api` (host), `SharedKernel`, `Infrastructure` (EF Core + SQLite, migrations, seed), `Modules/Identity`, `Modules/Claims` |
| `tests/` | xUnit: `ClaimsPlatform.Claims.Tests` (domain) and `ClaimsPlatform.Api.Tests` (integration, real SQLite) |
| `frontend/claims-web/` | Angular UI prototype on mock data (milestone 0.5), not yet connected to the API |

## Prerequisites

| Tool | Version used | Install (macOS) |
|---|---|---|
| .NET SDK | 10.0.404 (pinned by `global.json`) | `brew install --cask dotnet-sdk`, or the official installer for 10.0 |
| EF Core CLI | 10.0.x | `dotnet tool install --global dotnet-ef --version 10.0.*` |
| Node.js / npm | 24.x / 11.x | `nvm install 24` |
| Angular CLI | Pinned per project, added at the frontend milestone | Not installed globally. It will be a pinned devDependency of `frontend/`, run with `npx ng` |
| Git | any recent version | Xcode command-line tools |

The installed versions are recorded in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) §13.

## Local configuration (secrets)

The signing key and demo password are **never committed**. Set them once with .NET user-secrets. The API project already declares a `UserSecretsId`, so `init` isn't needed:

```bash
cd backend/src/ClaimsPlatform.Api
dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 48 | tr -d '\n')"   # single line, 64 characters
dotnet user-secrets set "Seed:DemoUserPassword" "<choose a local demo password, at least 12 characters>"
dotnet user-secrets list   # check both keys are set; this prints values locally only
```

Alternatively, use environment variables, for example in CI: `Jwt__SigningKey` and `Seed__DemoUserPassword`.

The API refuses to start if the signing key is missing or shorter than 32 bytes. User-secrets are stored outside the repository, in `~/.microsoft/usersecrets/`.

All seeded users are fictional `@demo.local` accounts. Only salted password hashes are stored in the database; the plain-text demo password exists only in your local user-secrets. The demo user list is in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) §12.

## Running the backend

From the repository root:

```bash
dotnet --version          # must print 10.0.4xx (pinned by global.json)
dotnet restore
dotnet build
dotnet test               # domain + integration tests; each test run uses its own throwaway SQLite file and generated secrets
dotnet run --project backend/src/ClaimsPlatform.Api --launch-profile http
```

In Development, startup applies the EF Core migrations and seeds the demo data into `backend/src/ClaimsPlatform.Api/claims.db`. The database file is git-ignored.

To apply migrations manually instead:

```bash
dotnet ef database update --project backend/src/ClaimsPlatform.Infrastructure --startup-project backend/src/ClaimsPlatform.Api --connection "Data Source=backend/src/ClaimsPlatform.Api/claims.db"
```

| URL | What it is |
|---|---|
| http://localhost:5186/swagger | Interactive API documentation (Development only) |
| http://localhost:5186/openapi/v1.json | OpenAPI document (Development only) |
| http://localhost:5186/health | Health check, including database connectivity |

**Endpoints:** all under `/api` (see Swagger for request and response schemas).

| Endpoint | Roles |
|---|---|
| `POST /auth/login`, `GET /auth/me`, `GET /markets` | Anonymous (login) / any signed-in user |
| `POST /claims` | Claimant |
| `GET /claims`, `GET /claims/{id}`, `GET /claims/{id}/activities` | Any, scoped: claimants see their own claims; staff see their authorised markets |
| `POST /claims/{id}/assign` | Manager (assign/reassign), ClaimsOfficer (self, unassigned claims only) |
| `POST /claims/{id}/request-information`, `/approve`, `/reject` | ClaimsOfficer (assignee) |
| `POST /claims/{id}/respond`, `/withdraw` | Claimant (owner) |
| `POST /claims/{id}/settle` | ClaimsOfficer (assignee) or Manager |
| `GET /users/officers` | Manager |
| `GET /reports/dashboard`, `/reports/exposure` (`?market=`) | Manager (authorised markets only) |
| `GET /reports/workload`, `/reports/performance` (`?market=`; performance also takes `?from=&to=`) | Manager (authorised markets), ClaimsOfficer (home market only) |

Commands require the claim's current `version`. A stale version returns `409`. Amounts are decimal strings, for example `"3200.50"`.

Lists are paginated (`page`, `pageSize` 1–100, default 20) and return `{ items, page, pageSize, totalCount }`. Every successful command records its audit entries and transactional-outbox events in the same database transaction. The events are stored only: publishing comes in milestone 5.

**Reporting:** exposure figures are *indicative*: they're based on claimed and approved amounts, and are not an actuarial reserve or a confirmed financial obligation. They are always reported per market and currency, never combined, with no currency conversion.

**Performance:** `/reports/performance` counts approvals, rejections and settlements from the audit trail, credited to whoever actually performed each action. Settlements by managers are listed separately. The window is UTC, with `from` inclusive and `to` exclusive. **Seeded durations are synthetic demonstration data**: every seeded decision takes 2.38 days.

**Known MVP limitations:** these are listed in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) §11.1. In short, same-timestamp activity ordering, ASCII-only case-insensitive name search, IP-based login rate limiting, and outbox events that are persisted but not yet published.

**Demo login:** call `POST /api/auth/login` with one of the fictional accounts in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) §12, such as `claimant.sg@demo.local`, `officer.sg@demo.local` or `manager.sea@demo.local`, and the demo password you set in user-secrets. In Swagger, select **Authorize** and paste the returned `accessToken`.

**Login protection:** `POST /api/auth/login` allows 10 attempts per client IP per 60 seconds. Further attempts get `429 Too Many Requests` with a `Retry-After` header. Change this under `RateLimiting:Login` (`PermitLimit`, `WindowSeconds`). Failed logins always return the same `401` response, whether the email is unknown or the password is wrong.

**If demo logins return 401:** check the API's startup log for a `Seed:DemoUserPassword` warning. If the password is missing or shorter than 12 characters, no users are created. Set a valid password and restart; the users are created automatically while the Users table is empty. Seeding is idempotent, so **changing the password after users exist doesn't update their hashes**. In that case, reset the demo data as described below.

To reset the demo data, stop the API, delete `backend/src/ClaimsPlatform.Api/claims.db`, and start it again.

## Running the complete application

Two terminals, from the repository root:

```bash
# Terminal 1: API on http://localhost:5186 (needs the user-secrets above)
dotnet run --project backend/src/ClaimsPlatform.Api --launch-profile http

# Terminal 2: Angular app on http://localhost:4200 (project-local, pinned Angular CLI)
cd frontend/claims-web
npm ci
npx ng serve
```

Open http://localhost:4200 and sign in with a demo account (for example `claimant.sg@demo.local`, `officer.sg@demo.local` or `manager.sea@demo.local`) using your local demo password.

- **API URL:** the frontend calls the API at `environment.apiBaseUrl` (`frontend/claims-web/src/environments/environment.ts`).
- **CORS:** allowed for `localhost:4200` and `127.0.0.1:4200` in Development.
- **Session storage:** the token is kept in `sessionStorage` for the tab session. This is a local MVP design, not production-grade (see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) §8.5).
- **Production build:** `npx ng build` (output in `frontend/claims-web/dist/`).

## History

An earlier backend prototype was removed so that implementation can restart from the approved architecture. It is preserved locally under the git tag `backend-prototype-snapshot`. Database files and build output were never committed.
