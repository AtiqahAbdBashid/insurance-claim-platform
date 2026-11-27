# Insurance Claims Management Platform

A prototype claims platform for claimants, claims officers and managers across six configurable demo APAC markets (SG, MY, HK, AU, TH, ID). Built as a modular monolith.

> Status: **Milestone 0 (architecture and planning) complete.** No application code yet. Implementation will proceed milestone by milestone, backend first, following [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) §14.

## Repository layout

| Folder | Contents |
|---|---|
| `CLAUDE.md` | Development instructions for AI-assisted work in this repo |
| `docs/` | Architecture, requirements analysis, schema, API contracts and roadmap. See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) |
| `journal/` | `AI_WORKING_JOURNAL.md`: the author's log of AI-assisted decisions |
| `backend/` | ASP.NET Core (.NET 10) Web API (placeholder; to be implemented) |
| `tests/` | xUnit backend test projects (placeholder; to be implemented) |
| `frontend/` | Angular + TypeScript client (placeholder; to be implemented) |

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

The signing key and demo password are **never committed**. Set them locally with .NET user-secrets once the API project exists (milestone 1):

```bash
cd backend/src/ClaimsPlatform.Api
dotnet user-secrets init
dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 64)"
dotnet user-secrets set "Seed:DemoUserPassword" "<choose a local demo password>"
```

Alternatively, use environment variables, for example in CI: `Jwt__SigningKey` and `Seed__DemoUserPassword`.

The API refuses to start if the signing key is missing or shorter than 32 bytes. User-secrets are stored outside the repository, in `~/.microsoft/usersecrets/`.

All seeded users are fictional `@demo.local` accounts. Only salted password hashes are stored in the database; the plain-text demo password exists only in your local user-secrets. The demo user list is in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) §12.

## History

An earlier backend prototype was removed so that implementation can restart from the approved architecture. It is preserved locally under the git tag `backend-prototype-snapshot`. Database files and build output were never committed.
