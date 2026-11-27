# Insurance Claims Management Platform

A prototype claims platform for claimants, claims officers and managers across six configurable demo APAC markets (SG, MY, HK, AU, TH, ID). Built as a modular monolith.

> Status: **Milestone 0: project skeleton.** Application code is not yet generated.

## Repository layout

| Folder | Contents |
|---|---|
| `backend/` | ASP.NET Core (.NET 10) Web API: host, shared kernel, infrastructure, and the Identity / Claims / Reporting modules |
| `tests/` | xUnit test projects for the backend (domain tests and API integration tests) |
| `frontend/` | Angular + TypeScript client (generated in a later milestone) |
| `docs/` | Architecture and design documentation, see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) |
| `journal/` | `AI_WORKING_JOURNAL.md`: the author's log of AI-assisted decisions |

## Prerequisites

- .NET 10 SDK and the `dotnet-ef` global tool
- Node.js (v24 used in development) and the Angular CLI

The architecture document (§13) lists the setup steps.

## Getting started

Instructions will be added as each milestone is implemented.
