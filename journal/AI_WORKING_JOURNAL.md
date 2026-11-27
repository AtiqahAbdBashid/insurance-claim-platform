# AI Working Journal

A chronological record of how this project was built with AI assistance: the prompts the author submitted, the AI's proposals and implementation choices, the author's decisions (including where the author challenged or overrode a recommendation), bugs found, and verification results.

**What this journal contains.** Not only approved decisions: it also records proposals, pending items and recommendations that were later changed or rejected. Each entry marks which is which, and "Later update" notes point to where a pending item was decided. Historical text is preserved as written at the time; corrections are added as notes rather than rewrites.

## Contents

1. [AI-assisted workflow](#ai-assisted-workflow)
2. [Executive summary](#executive-summary)
3. [Verification evidence key](#verification-evidence-key)
4. [Milestones and commits](#milestones-and-commits)
5. [Conventions](#conventions)
6. [Entries](#entries)
   - [2026-11-27: Return the project to the architecture and planning phase](#2026-11-27-return-the-project-to-the-architecture-and-planning-phase)
   - [2026-11-27: MVP schema scope and development guardrails](#2026-11-27-mvp-schema-scope-and-development-guardrails)
   - [2026-11-27: Visibility, money, secrets, seed data and prerequisites](#2026-11-27-visibility-money-secrets-seed-data-and-prerequisites)
   - [2026-11-27: Milestone 0 sign-off — remaining architectural decisions confirmed](#2026-11-27-milestone-0-sign-off--remaining-architectural-decisions-confirmed)
   - [2026-11-27: Milestone 0.5 — temporary frontend UI prototype for design approval](#2026-11-27-milestone-05--temporary-frontend-ui-prototype-for-design-approval)
   - [2026-11-27: Milestone 1 — backend foundation](#2026-11-27-milestone-1--backend-foundation)
   - [2026-11-27: Milestone 1 review — approvals and required improvements](#2026-11-27-milestone-1-review--approvals-and-required-improvements)
   - [2026-11-27: Local demo login returned 401 — investigation and resolution](#2026-11-27-local-demo-login-returned-401--investigation-and-resolution)
   - [2026-11-27: Milestone 1 sign-off — authentication verified manually and automatically](#2026-11-27-milestone-1-sign-off--authentication-verified-manually-and-automatically)
   - [2026-11-27: Milestone 2 — claims APIs, business workflows and transactional outbox](#2026-11-27-milestone-2--claims-apis-business-workflows-and-transactional-outbox)
   - [2026-11-27: Milestone 2 review — approvals, final verification and sign-off](#2026-11-27-milestone-2-review--approvals-final-verification-and-sign-off)
   - [2026-11-27: Milestone 3 — reporting, analytics and backend verification](#2026-11-27-milestone-3--reporting-analytics-and-backend-verification)
   - [2026-11-27: Milestone 3 refinement — historical performance endpoint and staff-visibility review](#2026-11-27-milestone-3-refinement--historical-performance-endpoint-and-staff-visibility-review)
   - [2026-11-27: Officer reporting permissions (D36) and Milestone 3 sign-off](#2026-11-27-officer-reporting-permissions-d36-and-milestone-3-sign-off)
   - [2026-11-27: Milestone 4 — frontend and backend integration](#2026-11-27-milestone-4--frontend-and-backend-integration)
   - [2026-11-27: Milestone 4 — manual browser acceptance (performed by the author)](#2026-11-27-milestone-4--manual-browser-acceptance-performed-by-the-author)
   - [2026-11-27: Retrospective addendum — prompts made before this journal existed](#2026-11-27-retrospective-addendum--prompts-made-before-this-journal-existed)
   - [2026-11-27: Milestone 5 — asynchronous event publishing, final verification and submission readiness](#2026-11-27-milestone-5--asynchronous-event-publishing-final-verification-and-submission-readiness)
   - [2026-11-27: Final submission-readiness review and author's final approval](#2026-11-27-final-submission-readiness-review-and-authors-final-approval)

## AI-assisted workflow

| Participant | Role |
|---|---|
| **Author** | Directed the development process; wrote and submitted every prompt; reviewed recommendations; approved, changed or rejected decisions; performed the manual acceptance testing; made and managed every milestone commit (`920dff9` onwards) |
| **ChatGPT** | Per the author: assisted with architectural planning, requirements analysis, technical discussions, prompt development, and reviewing Claude Code's implementation reports. Those sessions took place outside this repository and are not recorded here; Claude Code cannot verify their content |
| **Claude Code** | Worked in the repository: drafted the architecture proposals in `docs/ARCHITECTURE.md` in response to the author's prompts; inspected the repository; implemented, debugged and tested the code; ran builds and HTTP verification; wrote the documentation and this journal. Created exactly one commit: the pre-reset snapshot `1436dd4` and its tag `backend-prototype-snapshot`, **at the author's explicit authorisation** (local only, never pushed). It made no other commits |

**Notes:**
- Prompts are labelled **"Author-submitted prompt (abridged)"**: the author submitted them, and they are abridged quotations, not full transcripts. The author confirms that ChatGPT assisted with prompt development in general, but which individual prompts were prepared with its help is not recorded. So no individual prompt is labelled as ChatGPT-assisted.
- Recommendations attributed to Claude Code were generated by Claude Code. Where an entry gives reasoning the author didn't state, it is marked as Claude Code's summary or interpretation.

## Executive summary

**Most significant architectural decisions** (details in [docs/ARCHITECTURE.md](../docs/ARCHITECTURE.md) §2):
- **Modular monolith** (Identity, Claims, Reporting + SharedKernel), with HTTP-free domain modules (D1, D7, D29).
- **Lifecycle enforced inside the `Claim` aggregate**, with optimistic concurrency via `version` (D7).
- **Server-side role and market scoping**: 404 outside scope; officers limited to their home market (D5, D36).
- **Money:** `decimal`, decimal strings on the wire, exact EF Core aggregation, never combined across currencies (D10, D11, D24).
- **Append-only audit trail and transactional outbox**, with optional Kafka publishing at at-least-once delivery (D8, D9, D32, D38).
- **Backend contract authoritative** over the UI prototype (D28).

**AI recommendations challenged or overridden by the author:**
- Frontend-only restructuring → overridden; the project returned to the architecture phase.
- A mock backend and fixture export → rejected.
- One SG claimant → two, to demonstrate claimant isolation.
- IDR at 0 decimals → kept at 2 (ISO 4217).
- A global Angular CLI → project-local and pinned.
- `DECIMAL(18,4)` approved **only after verification**.
- Login timing/enumeration and message-based collision detection listed as limitations → the author required fixes.
- Manager-only reporting → officer team visibility added (D36).
- A logging publisher as the default → explicitly disallowed.

**Engineering improvements that resulted:**
- **Verification corrected Claude Code's own documentation.** An empirical check showed EF Core SQLite aggregates decimals exactly, contrary to Claude Code's earlier claim in ARCHITECTURE.md.
- **Defects caught by tests and fixed:**
  - timestamps serialised without `Z` (milestone 3);
  - a DI registration that would have stopped the API starting with default config (milestone 5);
  - login-timing enumeration, rate limiting and the collision classifier (milestone 1 review).
- **A security incident handled openly:** part of a local signing key was exposed in the conversation by a redaction error. It was disclosed and the key rotated; see "Local demo login returned 401".

**Current state:** a working MVP for local demonstration. It is **not production-ready**. The accepted limitations and production recommendations are in [docs/ARCHITECTURE.md](../docs/ARCHITECTURE.md) §11.1 and §15, and in [README.md](../README.md).

## Verification evidence key

The entries keep these kinds of evidence separate:

| Kind | Meaning |
|---|---|
| **Automated tests (run by Claude Code)** | `dotnet test` results actually run in the session (final: 201 passing) |
| **HTTP verification (run by Claude Code)** | Real HTTP requests against an isolated API instance with a scratch database |
| **Manual browser verification (reported by the author)** | Recorded as the author reported it. Claude Code had no browser automation and did not observe it |
| **Not verified** | Delivery to a real Kafka broker, a real consumer, and broker recovery. No broker was available |
| **Accepted MVP limitations** | Listed in the final approval entry and in ARCHITECTURE §11.1 |

## Milestones and commits

From the actual Git history (`git log`). Commit messages are reproduced exactly as committed, including cosmetic imperfections. Development durations are not recorded.

| Commit | Message | What it contains |
|---|---|---|
| `1436dd4` (tag `backend-prototype-snapshot`) | Snapshot: backend prototype before returning to planning phase | The earlier prototype, preserved before removal (not a milestone). **Created by Claude Code at the author's authorisation**; every later commit was made by the author |
| `920dff9` | Initial commit | **Milestone 0:** architecture, CLAUDE.md, journal; prototype removed |
| `c0e85bc` | feat: implement Angular UI prototype for claimant and staff portals | **Milestone 0.5:** UI prototype for design approval |
| `30c355d` | feat: implement backend foundation, authentication and persistence | **Milestone 1** (including review fixes) |
| `715d7de` | feat: implement claims workflows, audit trail and transactional outbox | Journal only: the "Milestone 1 sign-off" entry |
| `f9c8b78` | feat: implement claims workflows, audit trail and transactional outbox# | **Milestone 2** (code, tests, docs) |
| `4725827` | feat: implement claims reporting, workload and performance analytics | **Milestone 3** (including performance and D36) |
| `e87fa8d` | feat: integrate Angular portals with claims platform APIs | **Milestone 4** |
| `02d96bc` | feat: implement Kafka outbox publishing and finalise submission documentation | **Milestone 5** and the final review |

## Conventions

- Entries are in chronological order, newest last. All are dated 2026-11-27, the single working session.
- "D-numbers" refer to the decision log in [docs/ARCHITECTURE.md](../docs/ARCHITECTURE.md) §2.
- "Later update" blockquotes were added at the final editorial review to cross-reference decisions made after an entry was written. The original wording above them is unchanged.

### Entry template

```
### YYYY-MM-DD: <Decision title>
- **Context:**
- **Options considered:**
- **Decision:**
- **Reasoning:**
- **AI contribution:** (what the AI proposed / generated)
- **Author's review / changes:**
```

## Entries

### 2026-11-27: Return the project to the architecture and planning phase
- **Context:** The repository held a partially implemented backend that wasn't usable as a base:
  - Most hand-written C# source files were missing. Only project files, a template `Program.cs` and an EF Core `InitialCreate` migration remained, alongside build output and a local SQLite database.
  - The migration's schema had drifted from `docs/ARCHITECTURE.md`.
  - The frontend folder was empty.
- **Options considered:**
  1. Restructure as frontend-only, with an interceptor-based mock backend.
  2. Keep the existing backend prototype and continue from it.
  3. Remove the premature implementation and return to the architecture/planning phase, then implement milestone by milestone.
- **Decision:** Option 3.
  - A local git snapshot was created first (commit `1436dd4`, tag `backend-prototype-snapshot`), with no database files, build output or secrets, and not pushed to any remote.
  - Then the following were removed: the backend project files, the EF Core migrations, the test project shells, the solution file, the SQLite database files and all build output.
  - `docs/ARCHITECTURE.md` remains the source of truth.
  - No mock backend or frontend functionality is implemented at this stage.
  - No fixtures were exported from the old database. Fresh fictional seed data will be created during the backend implementation phase.
- **Reasoning** (first bullet as stated by the author; the others are Claude Code's rationale):
  - The assessment prioritises backend development, and the author wants a structured, incremental implementation process.
  - Starting from the approved architecture avoids carrying forward code and a schema that diverge from the design.
  - The snapshot keeps the earlier work recoverable for reference.
- **Claude Code contribution:** Inspected the project and identified the missing source, build artefacts and schema drift. Proposed the snapshot-then-remove approach. Carried out the approved snapshot and removals, and updated README and ARCHITECTURE status sections.
- **Author's review / changes:** Rejected the proposed mock backend and fixture export. Required that nothing sensitive is committed, that nothing is pushed, and that the final changes are left uncommitted for the author's own review.

### 2026-11-27: MVP schema scope and development guardrails
- **Context:** The removed prototype's migration differed from `docs/ARCHITECTURE.md`:
  - it had extra tables: `ClaimAssignments`, `ClaimDecisions`, `ClaimNumberSequences`, `ClaimDocuments`;
  - it had no `OutboxMessages` table;
  - its `ClaimActivities` table had no `Visibility` column.

  The author reviewed each difference.
- **Options considered:** For each extra table, adopting it into the architecture or keeping the simpler design in ARCHITECTURE.md. For the missing parts, dropping them or keeping them as specified.
- **Decision:**
  1. No `ClaimAssignments` table. The current assignment lives on `Claims`, and assignment history is recorded in `ClaimActivities` (D15).
  2. No `ClaimNumberSequences` table. Claim references are generated by the application, with a database uniqueness constraint (D16).
  3. Decision fields stay on `Claims`. No `ClaimDecisions` table (D17).
  4. `ClaimDocuments` and file uploads are deferred. The MVP supports text-based additional information submissions (D18).
  5. `OutboxMessages` and the `ClaimActivities.Visibility` column are retained as specified (D19).
  6. `global.json` will pin the installed .NET 10 SDK, and will be created during the backend implementation phase (D20).
  7. `CLAUDE.md` is created with project-specific development instructions:
     - backend first, with ARCHITECTURE.md as the approved source of truth;
     - the stack and the modular monolith;
     - REST plus the outbox, with Kafka later;
     - server-side role and market authorisation;
     - validation, audit trail and concurrency protection;
     - no overengineering;
     - build and test every milestone, and never claim unexecuted tests passed;
     - keep the journal genuine;
     - no automatic commits.
- **Reasoning** (Claude Code's summary; the author did not give a reason for each item):
  - Items 1–4 keep the MVP schema minimal and focused on the assessment requirements, without adding tables that the business rules don't need.
  - Item 5 keeps the reliable-event and audit-visibility guarantees from the approved architecture.
  - Item 6 avoids building on .NET 11, which is also installed, instead of the approved .NET 10 LTS.
  - Item 7 sets explicit guardrails for AI-assisted work.
- **Claude Code contribution:** Reported the schema inconsistencies and pointed out the need for an SDK pin. Updated ARCHITECTURE.md (D15–D20, §6.1, §6.2, §7, §8.2, §10, §11, §13, §14) and drafted CLAUDE.md. The following details are Claude Code proposals that the author hasn't separately confirmed:
  - the claim reference format and the retry-on-collision rule (§6.1);
  - the activity action and visibility table (§6.2);
  - `rollForward: latestPatch` in `global.json`.
- **Author's review / changes:** Made decisions 1–7 above. ARCHITECTURE.md and CLAUDE.md changes are awaiting the author's review before commit.
> **Later update (editorial cross-reference, added at final review):** the three Claude Code proposals listed above were later decided by the author in the next entry: the claim reference format (item 1, approved), the visibility table (item 2, replaced by the author's D21 rules), and `rollForward: latestPatch` (item 3, approved). Committed in `920dff9`.

### 2026-11-27: Visibility, money, secrets, seed data and prerequisites
- **Context:** The previous consistency review left several items open:
  - claim reference details;
  - activity visibility;
  - how money is represented in JSON;
  - when claimants may submit information;
  - JWT key handling;
  - earlier unconfirmed decisions;
  - seed data;
  - prerequisites.

**Author decisions:**
1. **Claim reference:** the proposed format is approved, with database-level uniqueness and a bounded retry on collision (D16, §6.1).
2. **Activity visibility (D21):**
   - Claimants see status, information requests, their own responses, official decisions and settlement updates.
   - Internal assessment notes, assignment history and staff-only discussions stay confidential.
   - Claimant-facing decision explanations are kept separate from internal officer notes.
   - Visibility is enforced in the backend.
3. **.NET SDK:** `rollForward: latestPatch` is approved. Verify the installed SDK version before creating `global.json` (D20).
4. **Financial amounts (D10, D11):**
   - `decimal` in C#;
   - decimal strings in REST requests, responses and event payloads, with `CurrencyCode`;
   - precision specific to each currency;
   - exposure aggregated by market and currency, never summed across currencies;
   - foreign-exchange conversion deferred beyond the MVP.
5. **Additional claimant information:** only when an officer requests it and the claim is `PendingInformation`. Unprompted submissions are deferred (D18).
6. **JWT signing key:** environment variables or .NET user-secrets; never commit keys, credentials or secrets; document the local setup (D22).
7. **Earlier decisions** (D6, D7, D12–D14, the HTTP error rules and the claim lifecycle): to be presented in a table for explicit confirmation. They are **not approved yet**.
8. **Seed data:** add a second Singapore claims officer. Include fictional claims with varied statuses, assignments and liability amounts (D23).
9. **Prerequisites:** check the installed versions and recommend install commands. Install nothing without approval.

**Claude Code recommendations (included in ARCHITECTURE.md, not separately confirmed by the author):**
- **Database precision `DECIMAL(18,4)`** instead of (18,2), so a market whose currency has up to 4 decimals can be added without a schema change (§6.3).
- **Strict amount-string format** (`^\d{1,14}(\.\d{1,4})?$`, invariant culture), with responses formatted to exactly `CurrencyDecimals`.
- **Retries exhausted → 500 ProblemDetails** after 3 attempts in total.
- **Separate fields and an action for decisions:**
  - `Claims.DecisionReason` renamed to `DecisionExplanation` (claimant-facing);
  - `decisionExplanation` and `internalNotes` request fields on approve and reject;
  - a new Internal `InternalNote` activity action.
- **Claimant view hides staff:** no `assignedOfficer`, and claimant-visible activities show the actor's role, not staff names.
- **Startup fails** if the JWT key is missing or shorter than 32 bytes. `Jwt:Issuer` and `Jwt:Audience` stay in `appsettings.json`.
- **Demo password from configuration** (`Seed:DemoUserPassword`) instead of being documented in the README. This resolves a conflict with the "never commit credentials" decision.
- **One claimant per market** (6 claimants), because a claim's market comes from its claimant. Without this, some markets would have no claims.
- **The seed-coverage rules** in §12.
- **The HTTP error mapping table** (§8.0), marked pending.

**Observed facts from the prerequisite check (2026-11-27):**
- **.NET SDKs:** 10.0.404 and 11.0.100 are installed. The repo currently resolves to 11.0.100.
- **Runtimes and tools:** ASP.NET Core runtime 10.0.15; `dotnet-ef` 10.0.15.
- **Frontend tooling:** Node v24.21.0, npm 11.19.0. The Angular CLI is not installed; the current version is 22.3.0, which supports Node `^24.15.0`.
- **Other:** Git 2.39.3. Docker is not installed and not needed for the MVP.

- **Claude Code contribution:** Ran the version checks. Updated ARCHITECTURE.md (D10, D11, D18, D20–D23, §4.5, §6–§9, §11–§14), README.md and CLAUDE.md. Prepared the confirmation table for item 7.
- **Author's review / changes:** **Reviewed and confirmed on 2026-11-27, with modifications.** See the next entry. All Claude Code recommendations above were approved, except where that entry records a challenge or change.

### 2026-11-27: Milestone 0 sign-off — remaining architectural decisions confirmed
- **Context:** Final review of the earlier decisions still awaiting confirmation (D6, D7, D12–D14, the HTTP error rules, the claim lifecycle) and of Claude Code's recommendations in the previous entry.

**Author decisions:**
1. **Approved:**
   - D6: explicit business-action endpoints;
   - D7: lifecycle enforced inside the `Claim` entity;
   - D12: one shared database context with per-module configuration;
   - D13: no MediatR or generic repositories;
   - D14: no Team entity for the MVP;
   - the HTTP error-handling rules.
2. **Claim lifecycle approved, with conditions:**
   - withdrawal must be authorised (owning claimant only);
   - withdrawal is impossible after approval, rejection or settlement;
   - all valid transitions and terminal states must be documented explicitly (§7.1, §7.2).
3. **`DECIMAL(18,4)` approved as the intended precision**, on condition that the actual storage and aggregation behaviour of EF Core and SQLite is verified. Don't assume SQLite enforces precision, and financial calculations must never go through floating-point.
4. **Strict amount-string format approved**, with documented validation rules (§6.3.1).
5. **Approved:**
   - renaming `DecisionReason` to `DecisionExplanation`;
   - the `InternalNote` action;
   - hiding staff names, internal notes and assigned-officer identity from claimant responses.
6. **Demo passwords come from configuration.** Only hashes are stored. Never commit passwords or signing keys.
7. **Seed data:** at least **two claimants and two officers in Singapore**, to show both workload comparison and claimant data isolation. Other markets may keep one of each.
8. **HTTP 500 approved** when claim-reference retries are exhausted. The failure is logged internally, with no implementation details sent to the client.
9. **IDR stays at 2 decimals (ISO 4217).** Other precisions are tested in isolated unit tests, with no seventh production market (D25).
10. **Exposure definitions (D24):**
    - open claimed exposure;
    - approved unpaid liability;
    - a combined indicative outstanding exposure.

    `Settled`, `Rejected` and `Withdrawn` claims are excluded, all figures are per market and currency, and claimed exposure must not be described as an actuarial reserve or confirmed obligation.
11. **A standalone internal-notes endpoint is deferred.** Notes captured during approve and reject are sufficient for the MVP.
12. **Angular CLI installation is deferred** until frontend implementation, and will then be project-local and version-pinned rather than global (D26).

**Claude Code recommendations challenged or changed by the author:**

| Claude Code recommendation | Author's change | Reason |
|---|---|---|
| One claimant per market (6 claimants) | Two claimants in SG | Also demonstrates claimant-to-claimant data isolation, not just workload comparison |
| Possibly change IDR to 0 decimals so the demo exercises a different precision | Keep IDR at 2 (ISO 4217); test other precisions in isolated unit tests | Follow the standard and don't add production scope for demonstration only |
| A possible standalone internal-notes endpoint | Deferred | Notes at approve and reject are enough for the MVP |
| Install the Angular CLI globally (`npm install -g @angular/cli@22`) | Deferred, then project-local and pinned | Reproducibility; no machine-wide installs *(Claude Code's interpretation; the author stated the preference only)* |
| `DECIMAL(18,4)`, with aggregation said to require in-memory summing because "SQLite can't SUM/ORDER BY decimals" | Approved only after verification | The author asked for actual behaviour to be verified rather than assumed |
| Two exposure totals | A third, combined indicative total, plus explicit exclusions and a labelling rule | Avoid describing claimed exposure as a reserve or confirmed obligation (author); clearer for managers *(Claude Code's interpretation)* |

**Verification result (run by Claude Code, 2026-11-27):**
- **Setup:** a throwaway console probe outside the repository, using .NET SDK 10.0.404 and EF Core SQLite 10.0.15, restored from the local NuGet cache only. No packages were downloaded, and nothing was added to the project.
- **Storage:**
  - `HasPrecision(18,4)` generates a plain `TEXT` column, and precision isn't enforced. `1.23456789` was stored unchanged.
  - Values are stored as canonical text, so `4200.50` becomes `"4200.5"`.
- **LINQ:**
  - comparisons and ordering translate to `ef_compare`;
  - `Sum` and `Max` translate to `ef_sum` and `ef_max`, which EF registers and computes in `System.Decimal`;
  - `0.1 + 0.2 = 0.3` exactly.
- **Raw SQL:** SQLite's native `SUM` over the same column returns a `real`: `0.1 + 0.2 = 0.30000000000000004`.
- **This corrected an earlier Claude Code statement** in ARCHITECTURE.md, which said decimal aggregation must happen in memory.
- **Rules adopted in §6.3.2:**
  - money is aggregated only through EF Core LINQ, never raw SQL;
  - scale is enforced by validation and domain invariants;
  - an integration test pins exact `ef_sum` behaviour.

- **Claude Code contribution:**
  - ran the verification probe;
  - updated ARCHITECTURE.md: D6, D7, D12–D14 confirmed, D21 and D23 amended, D24–D26 added, §4.2, §6.3.1, §6.3.2, §7.1, §7.2, §8.0, §8.3, §11, §12, §13, §14;
  - updated README.md, CLAUDE.md and this journal.
- **Author's review / changes:** Decisions 1–12 above are the author's. Milestone 0 is considered complete once these documentation updates are reviewed. Milestone 1 starts only on the author's instruction. All changes are uncommitted, pending the author's own commit.

### 2026-11-27: Milestone 0.5 — temporary frontend UI prototype for design approval
- **Context:** Before starting backend Milestone 1, the author asked to preview and approve the UI/UX design of the claimant and staff portals.
- **Important:** this is a **temporary, throwaway UI prototype for design approval only. It is not the final frontend implementation.**
  - It has no real authentication, no API calls, no database and no business logic.
  - Actions such as submit, approve, reject, settle and assign only show a "Prototype" message.
  - The real frontend will be built in milestone 4 against the real API, and may reuse or replace parts of this prototype once the design is approved.

**Author decisions (from the request):**
- Add milestone 0.5 before milestone 1.
- One Angular app containing both the claimant and staff portals.
- A professional, minimalist enterprise look, responsive on desktop and mobile, with no Chubb branding or proprietary assets.
- Fresh fictional mock data consistent with ARCHITECTURE.md, kept separate from the UI components.
- A demo switch between claimant, officer and manager views.
- A project-local, version-pinned Angular CLI.
- Timeboxed to 15–20 minutes.
- No approved architectural decisions changed.

**Effect on D26:** the Angular CLI is now installed during milestone 0.5 instead of milestone 4, at the author's explicit request. The decision itself still holds: the CLI is project-local, pinned, and not installed globally.

**Claude Code implementation choices (for the author's review):**
- **Versions:** Angular 22.3.0, with `@angular/cli` 22.3.0 pinned as a devDependency. Every dependency in `package.json` is pinned exactly, and `.npmrc` sets `save-exact=true`. Generated with `npx @angular/cli@22.3.0 new`, using `--skip-tests`, `--ssr=false` and SCSS.
- **Styling:** no UI component library. A small custom design system lives in `src/styles.scss`: an original neutral navy and teal palette, system fonts, no external fonts or assets, and a "CP" text mark.
- **Structure:**
  - `core/models.ts`: view models that mirror §8 of ARCHITECTURE.md;
  - `core/mock/`: the fictional data and a read-only `MockDataService`;
  - `core/demo-session.service.ts`: the persona switcher, which is **not** authentication;
  - `shared/`: amount pipe, status badge, timeline, market filter, icons, toast;
  - `layout/shell.ts`;
  - `features/claimant/*` and `features/staff/*`, lazy-loaded by route.
- **The prototype reflects approved decisions:**
  - amounts are decimal strings, formatted without converting them to JavaScript numbers (§6.3);
  - exposure is shown per market and currency with the D24 names and the "not a reserve" footnote;
  - claimant views hide Internal activities and staff names (D21);
  - claimants and staff see only claims in their own scope, and a "not found" page mimics the 404 rule;
  - market filters are limited to the caller's authorised markets;
  - separate fields for the claimant-facing explanation and internal notes;
  - text-only information responses, with no upload controls (D18);
  - exposure figures in the mock data are pre-computed. There is no money arithmetic in the client.
- **Verification (actually run):**
  - `npx ng build` succeeded with no warnings (initial bundle 291.89 kB raw, 78.71 kB transferred);
  - `ng serve` is running at http://127.0.0.1:4200/;
  - routes `/`, `/login`, `/claimant`, `/staff/queue` and `/staff/claims/c01` returned HTTP 200.

  The visual design has not yet been reviewed in a browser. That's the author's review step.

- **Author's review / changes:** Pending design review and approval. No commits made.
> **Later update (editorial cross-reference, added at final review):** the author approved the design ("Design approved") before milestone 1, and the milestone 1 prompt states that milestones 0 and 0.5 were completed and committed. The prototype is in commit `c0e85bc`. It was later replaced by the real integration in milestone 4.

### 2026-11-27: Milestone 1 — backend foundation
- **Author-submitted prompt (abridged):**
  > "Act as a Senior ASP.NET Core Software Engineer … You are now authorised to begin Milestone 1: Backend Foundation."

  It had eight sections:
  1. Development environment: verify the SDKs, `global.json` (10.0.404, latestPatch), solution, tests, only necessary dependencies.
  2. Domain layer: entities, lifecycle in `Claim`, claim reference with database uniqueness and bounded retry, currency-specific validation, `decimal` only.
  3. Persistence: EF Core 10 and SQLite, shared context with per-module configuration, indexes, constraints, concurrency, an initial migration that is verified to apply, the §6.3.2 decimal rules.
  4. Auth: JWT login, the three roles, market and ownership scope, password hashing, user-secrets and environment variables, never hard-code secrets.
  5. Seed data: the 16 approved users (2 SG claimants and 2 SG officers), claims across the lifecycle, idempotent, hashes only.
  6. API foundation: OpenAPI and Swagger, DI, ProblemDetails, a health endpoint, CORS for Angular, money as strings.
  7. Preserve the frontend and report contract mismatches.
  8. Testing and verification.

  **Restrictions:**
  - no workflow or reporting endpoints, Docker, Kafka, MediatR or generic repositories;
  - no deferred features or commits;
  - timebox 25–30 minutes.

**Author's approved decisions applied:** D1–D26, the milestone scope above, and the D25 testing approach (test-only 0- and 3-decimal markets).

**Claude Code implementation choices (for review):**
- **Projects:**
  - `backend/src/` contains `ClaimsPlatform.Api` (host), `SharedKernel`, `Infrastructure`, `Modules/Identity` and `Modules/Claims`;
  - `tests/` contains `ClaimsPlatform.Claims.Tests` (domain) and `ClaimsPlatform.Api.Tests` (integration);
  - `ClaimsPlatform.sln` in classic `.sln` format, to match §10;
  - **the Reporting module isn't created yet**, because it has no content until milestone 5.
- **Endpoints and data access:**
  - minimal APIs grouped per module (`Endpoints/`), not controllers;
  - modules depend on the base `DbContext` (`Set<T>()`), registered as the Infrastructure `AppDbContext`. That gives D12 and D13 without a reference cycle, and no repositories;
  - cross-module foreign keys (to Users and Markets) are declared in `AppDbContext`.
- **Domain:**
  - assign and reassign are a single `Claim.AssignTo` method, matching the single `/assign` endpoint in §8.2;
  - besides the state checks (409), the aggregate also enforces ownership (withdraw and respond), assignee rules (decide, request-info, settle), "only a manager reassigns", and "officer market must match the claim". These raise `DomainForbiddenException` (403) or `DomainValidationException` (400);
  - `Approve` takes the `MarketDefinition` to get the currency precision. Claude Code briefly added a `Claims.CurrencyDecimals` column, then removed it because it isn't in the approved §6 schema.
- **Persistence:**
  - `Claims.Version` is an EF concurrency token, incremented by every mutation. A test confirms that the losing concurrent assignment raises `DbUpdateConcurrencyException`, which maps to 409, and leaves no audit row;
  - `ClaimReferenceWriter` retries on a SQLite unique violation for `Claims.ClaimNumber`, at most 3 attempts in total, then throws `ClaimReferenceGenerationException`, which maps to a generic 500 and an error log. It detects the violation through SQLite's error message text, which is provider-specific;
  - the `OutboxMessages` table is in the initial migration (D19). The dispatcher arrives in milestone 6.
- **Auth:**
  - JWT HS256 tokens via `JsonWebTokenHandler`;
  - claims are `sub`, `role`, `market` and multi-valued `markets`. `MapInboundClaims` is false;
  - the app fails at startup if `Jwt:SigningKey` is missing or under 32 bytes;
  - `PasswordHasher<User>` (PBKDF2), with rehash-on-login if needed;
  - one generic 401 for an unknown user, a wrong password or an inactive account;
  - `CurrentUserScope` re-reads the user and market grants from the database on each request;
  - role policies `Claimant`, `ClaimsOfficer`, `Manager` and `Staff`.
- **Seed data:**
  - the 16 users, and the 20 claims from the approved frontend mock (same people, references and amounts);
  - **4 additional claims** (HK, AU, TH, ID), so every market has at least 3, as §12 requires. That makes 24 instead of the "about 30" in §12;
  - claims replay real domain transitions, and the seeder checks that each ends in its expected status;
  - the demo password must be at least 12 characters; if it's missing, users aren't seeded and a warning is logged;
  - Development only: migrate and seed on startup (`Database:MigrateOnStartup`, `Seed:Enabled`).
- **API host:**
  - `Microsoft.AspNetCore.OpenApi` generates the document, and `Swashbuckle.AspNetCore.SwaggerUI` only renders the UI, with a bearer security scheme;
  - `IExceptionHandler` maps exceptions to ProblemDetails (§8.0), and `UseStatusCodePages` turns empty error responses into ProblemDetails;
  - CORS origins come from configuration (`localhost:4200` and `127.0.0.1:4200` in Development).

**Dependencies introduced:**
- EF Core Sqlite, Relational and Design 10.0.15;
- `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.15;
- `Microsoft.AspNetCore.OpenApi` 10.0.15;
- `Swashbuckle.AspNetCore.SwaggerUI` 11.0.1;
- `Microsoft.AspNetCore.Mvc.Testing` 10.0.15 (tests only);
- the xUnit template packages.

**Challenges:**
- `ToTable` needs EF Core *Relational*, which caused the first build failure. Fixed by referencing `Microsoft.EntityFrameworkCore.Relational` in the modules.
- One test bug: tuple equality on arrays compares references, not contents.
- One nullability warning in a test.
- A zsh glob error aborted the first live-run script. Re-ran it as a bash script.

**Verification (actually run):**
- `global.json` makes `dotnet --version` report 10.0.404. It reported 11.0.100 before.
- `dotnet restore` and `dotnet build` succeeded with 0 warnings and 0 errors.
- The `InitialCreate` migration was created, then applied with `dotnet ef database update` to a scratch database: 6 tables plus history.
- **`dotnet test`: 138 passed, 0 failed** (114 domain, 24 integration). This covers:
  - the full §7.2 transition matrix;
  - ownership and assignee rules;
  - the §6.3.1 amount rules and per-currency precision with test-only markets;
  - market time zones;
  - scope and visibility;
  - the reference format;
  - exact `ef_sum` aggregation (SG open total 40770.75, and 0.1 + 0.2 = 0.3);
  - concurrency;
  - the bounded reference retry;
  - seed coverage and idempotency;
  - salted hashes;
  - login success and failure;
  - token validation;
  - startup failing without a key;
  - OpenAPI, Swagger and CORS.
- **Live `dotnet run`** with throwaway environment-variable secrets and a scratch database:
  - `/health` returned 200 "Healthy", and `/openapi/v1.json` and `/swagger` returned 200;
  - login with a wrong password returned 401, and `/me` without a token returned 401;
  - manager login, `/me` (SG, ID, MY, TH) and `/markets` (6 markets) worked;
  - the CORS preflight allowed `http://localhost:4200`;
  - the database held 6 markets, 16 users, 24 claims and 65 activities;
  - every password hash had the PBKDF2 v3 prefix, and the plain password appeared in 0 rows.

  The author's own user-secrets and `claims.db` weren't touched.

- **Author's review / changes:** Pending milestone 1 review. No commits made.
> **Later update (editorial cross-reference, added at final review):** superseded references in this entry:
> - "the Reporting module isn't created yet, because it has no content until milestone 5": the roadmap was renumbered in the next entry, and Reporting became **milestone 3**;
> - "The dispatcher arrives in milestone 6": dispatch became **milestone 5**;
> - the review outcome is in "Milestone 1 review" and "Milestone 1 sign-off"; committed in `30c355d`.

### 2026-11-27: Milestone 1 review — approvals and required improvements
- **Author-submitted prompt (abridged):**
  > "I have reviewed the Milestone 1 completion report … Approved implementation decisions … Required improvements before closing Milestone 1: authentication security, claim reference collision handling, frontend/backend contracts, roadmap … Timebox 5–10 minutes … Stop after verification and report whether Milestone 1 is ready to commit."

**Author approvals:**
- 24 seed claims instead of about 30.
- The Reporting module project is deferred until reporting work begins.
- Lifecycle methods may enforce business permissions, **provided the domain stays independent of HTTP concepts and status codes**.
- A shared assign/reassign method.
- Minimal APIs.
- Direct `DbContext` use without repositories.
- A 12-character minimum for the demo password.
- Officer GUIDs in internal assignment entries are acceptable for the MVP.

**Claude Code findings the author challenged (required changes) and why:**
| Finding in Claude Code's Milestone 1 report | Author's requirement | Reason |
|---|---|---|
| A login timing difference reveals whether an email exists, and there's no rate limiting (listed as a limitation) | Verify against a dummy hash for unknown emails; give identical failure responses; add built-in rate limiting; add non-timing tests | Account enumeration and password guessing are security risks, not acceptable limitations *(Claude Code's summary of the author's requirement)* |
| The reference retry detects collisions by matching message text | Use SQLite error codes where possible; retry only duplicate-reference violations; document any remaining message dependence | Message matching is fragile, and could retry unrelated failures |
| Six frontend/backend contract differences | The backend is authoritative (GUIDs, §8.2 shapes, `version`, a separate activities endpoint, seed and report figures); define the activity DTO; don't change the frontend now | The mock is temporary; the API is the system of record |
| The roadmap still listed tests as milestone 3 and reporting as milestone 5 | Reporting becomes milestone 3; fix inconsistent references | Matches the author's current development roadmap |

**Claude Code implementation choices:**
- **Login:**
  - `DummyPasswordHash` creates one real PBKDF2 hash of a random, discarded secret per process. Unknown emails are verified against it, so every login runs exactly one verification;
  - one `InvalidCredentials()` result is used for unknown email, wrong password and inactive account.
- **Rate limiting:**
  - `AddRateLimiter`, a fixed window per client IP, `RateLimiting:Login` (default 10 attempts per 60 s, no queueing);
  - 429 ProblemDetails with `Retry-After`, applied only to `POST /api/auth/login`;
  - **limitation:** behind a proxy, forwarded headers are needed; documented in §11.
- **Collision handling:**
  - a new `IClaimNumberConflictDetector` in the Claims module, with `SqliteClaimNumberConflictDetector` in Infrastructure. It checks the structured codes (19 / 2067) first, then the `Claims.ClaimNumber` column in the message;
  - **remaining limitation:** SQLite exposes no structured constraint name, so the column is still identified from message text. Documented in §6.1 and pinned by tests against real SQLite errors.
- **Domain independence:**
  - removed status codes from domain and SharedKernel doc comments;
  - **removed the `Microsoft.AspNetCore.App` framework reference from the Claims module**, so the domain can't reference HTTP types. It builds without it.
- **Documentation:**
  - ARCHITECTURE.md: D7 amended; D27 (login hardening) and D28 (backend contract authoritative) added; the §8.2 activity response DTO (staff vs claimant view, server-side redaction); a new §8.4 with integration rules; §6.1 and §11 updated; §13 Angular CLI row corrected; §14 roadmap renumbered (0, 0.5, 1 done; 2 claims workflow, **3 Reporting module**, 4 frontend integration, 5 outbox/events; tests inside every milestone);
  - README: login protection;
  - CLAUDE.md: domain transport-agnostic rule and contract-authority rule;
  - the outbox comment now refers to milestone 5.

**Verification (actually run):**
- `dotnet build` succeeded with 0 warnings and 0 errors.
- **`dotnet test`: 144 passed, 0 failed** (114 domain, 30 integration; was 138). The 6 new tests cover:
  - an unknown email still performing exactly 1 hash verification, counted with a spy hasher rather than measured by time;
  - unknown-email and wrong-password responses being identical apart from `traceId`;
  - the 4th login in the window returning 429 problem+json with `Retry-After`, while `/health` is unaffected;
  - a foreign-key violation propagating after **1** attempt, with no retry;
  - a real duplicate reference reporting SQLite codes (19, 2067) and being classified as a duplicate;
  - the classifier rejecting unique violations on other columns, foreign-key, NOT NULL and non-SQLite errors.
- **Live `dotnet run`** with throwaway secrets and a scratch database: health 200, OpenAPI and Swagger 200, wrong-password login 401, `/me` without a token 401, manager login and `/me` OK, markets 6, CORS preflight OK, 6/16/24 seeded, hashes only.
- **Repository checks:** frontend unchanged (0 changes); nothing tracked or untracked-to-commit matches `*.db`, `bin/`, `obj/`, `node_modules` or `dist`; no secret values found.

- **Author's review / changes:** Pending. Ready for the author's commit if accepted. No commits made.
> **Later update (editorial cross-reference, added at final review):** accepted after the login investigation; see "Local demo login returned 401" and "Milestone 1 sign-off". Code committed in `30c355d`; the sign-off entry was committed later, in `715d7de`.

### 2026-11-27: Local demo login returned 401 — investigation and resolution
- **Author-submitted prompt (abridged):** "The seeded claimant account consistently returns 401 Unauthorized. Investigate and resolve the local demo authentication issue … Do not print passwords, password hashes, JWT signing keys or access tokens … If the development database needs to be recreated, ask for my approval first."

**Investigation (Claude Code, all checks redacted):**
- **Which database:** the running API (Development, port 5186) used `backend/src/ClaimsPlatform.Api/claims.db`. That's the default connection string, and nothing overrode it.
- **Environment variables:** no `Jwt__*`, `Seed__*` or `ConnectionStrings__*` variables were set in the API process or in the shell. Environment variables would take priority over user-secrets, but none applied.
- **Database contents:** 6 markets and the migration were present, but **0 users and 0 claims**. `claimant.sg@demo.local` didn't exist.
- **Secrets, inspected for shape only (values never read out):** `Seed:DemoUserPassword` was **shorter than the approved 12-character minimum**.

**Root cause:** the seeder (correctly) refused to create users with a too-short demo password, and claims weren't seeded because there were no users. Every login therefore returned the generic 401, by design. The authentication code was working correctly.

**Contributing factors (Claude Code):**
- The seeder's warning said the password was "not configured" even when it was configured but too short, which was misleading.
- Idempotent seeding wasn't the cause, because the Users table was empty. It *would* block a password change once users exist; that's now documented in the README.

**Incident during the investigation (Claude Code error):**
- `openssl rand -base64 64`, the command Claude Code had put in the README, wraps long output onto several lines, so the stored JWT signing key contained a line break.
- Claude Code's redacted `dotnet user-secrets list` check filtered only the first line of each value, so **a trailing portion of the local signing key was printed into the conversation** (the value is not reproduced anywhere in this repository).
- Claude Code disclosed this immediately and recommended rotating the key. The author rotated it.
- Fix: the README command is now `openssl rand -base64 48 | tr -d '\n'`, which produces single-line output. Later checks reported only whether a secret met its minimum and was single-line, never its value or exact length.
- **Lessons learned:** redaction must handle multi-line values, so it's safer to report properties (present, long enough, single-line) than to filter printed output; key-generation commands should produce single-line output; any accidental exposure is disclosed immediately and the key rotated.

**Resolution:**
- **Author:**
  - rotated `Jwt:SigningKey`;
  - set a valid demo password of 12+ characters;
  - restarted the API.

  No database reset was needed: users were seeded on startup because the table was empty.
- **Claude Code changes (logging and docs only; login logic unchanged):**
  - the seeder warning now tells "not configured" and "shorter than 12 characters" apart, and says demo logins will fail;
  - README: corrected key command and an "If demo logins return 401" note.

  Build clean; **144/144 tests pass**.

**Verification (actually run against the author's running API; no secrets, hashes or tokens printed):**
- **Secrets shape (no values or exact lengths recorded):** the demo password meets the 12-character minimum; the signing key is a single line and meets the 32-byte minimum.
- **Database:** 6 markets, 16 users (7 claimants, 7 officers, 2 managers), 4 manager market grants, 24 claims (SG 9; AU, HK, ID, MY, TH 3 each), 65 activities. SG has all 7 statuses, and 2 SG claimants and 2 SG officers. All 16 password hashes use the PBKDF2 v3 format and are distinct (salted). No row contains the plain-text password.
- **Logins:**

  | Account | Login | `/me` | Role | Authorised markets | `/api/markets` |
  |---|---|---|---|---|---|
  | `claimant.sg@demo.local` | 200 | 200 | Claimant | SG | 200 (6 active) |
  | `officer.sg@demo.local` | 200 | 200 | ClaimsOfficer | SG | 200 |
  | `manager.sea@demo.local` | 200 | 200 | Manager | SG, ID, MY, TH | 200 |
  | `manager.north@demo.local` | 200 | 200 | Manager | HK, AU | 200 |

- **Negative checks:** a wrong password returned 401; `/api/markets` and `/api/auth/me` without a token returned 401.
- **Repository:** frontend unchanged; `claims.db` is git-ignored; no database, `bin`/`obj`, `node_modules` or `dist` files are tracked or waiting to be committed.

- **Author's review / changes:** Milestone 1 assessed as ready to commit, pending the author's own commit. No commits made, and milestone 2 not started.

### 2026-11-27: Milestone 1 sign-off — authentication verified manually and automatically
- **Root cause and resolution:** see the previous entry.
  - **Cause:** the demo password was shorter than the 12-character minimum, so the seeder created no users and every login returned 401 by design.
  - **Fix:** the author set a valid password, rotated the JWT signing key (part of the old key had been exposed by a Claude Code redaction error), and restarted the API.
  - **Code:** the login logic was unchanged. Only the seeder warning text and the README were changed.
- **Author's manual verification:** the author signed in through Swagger (`POST /api/auth/login`) after rotating the key and setting the password. Reported as successful.
- **Claude Code re-check (actually run, no secrets printed):**

  | Account | Login | `/me` | Role | Markets |
  |---|---|---|---|---|
  | `claimant.sg` | 200 | 200 | Claimant | SG |
  | `officer.sg` | 200 | 200 | ClaimsOfficer | SG |
  | `manager.sea` | 200 | 200 | Manager | SG, ID, MY, TH |

  The wrong-password control returned 401.
- **Commit readiness:**
  - 59 files are staged by the author;
  - the staged set contains no `*.db`, `bin`/`obj`, `node_modules`, `dist`, user-secrets file or secret values;
  - last full run: build clean, **144/144 tests passing**.
- **Status:** Milestone 1 complete and ready for the author's commit. No commits were made by Claude Code, and milestone 2 has not started.

### 2026-11-27: Milestone 2 — claims APIs, business workflows and transactional outbox
- **Author-submitted prompt (abridged):**
  > "Act as a Senior ASP.NET Core Software Engineer … You are now authorised to begin Milestone 2: Claims APIs and Business Workflows."

  It had nine sections:
  1. Claimant functionality: submit, own list and detail, visible activities, respond, withdraw, view decisions. Identity, market and currency come from the database.
  2. Officer functionality: queue, filters, search, pick-up, request information, approve, reject, settle.
  3. Manager functionality: authorised-market claims, eligible officers, assign and reassign. Reporting deferred.
  4. Business rules: reuse the domain, no rules in handlers, version-based concurrency, 404 out of scope.
  5. Audit and visibility: atomic audit entries, server-side redaction, no misleading audit entries on failure.
  6. **Asynchronous event foundation:** the approved event contracts and a transactional outbox, with no broker; distinguish persisted from published events.
  7. API contracts and OpenAPI.
  8. Tests.
  9. Live verification.

  **Restrictions:** no frontend changes, no reporting, no deferred features, no commits.

**Author decisions applied:**
- D1–D28 and the scope above.
- **Outbox persistence brought forward into milestone 2** at the author's request. §14 is updated so milestone 5 now covers dispatch and publishing.

**Claude Code implementation choices (for review):**
- **Endpoint placement:** the Claims HTTP endpoints are in the API host (`Api/Endpoints/ClaimsEndpoints.cs`), not in the module, so the Claims module stays free of ASP.NET Core (the milestone 1 decision). Identity keeps its own endpoints. **Pending approval.**
- **Application layer (`ClaimsService`, no MediatR):**
  - validates request shape (field-level 400s), resolves the scope with `ApplyScope` (404 outside it), checks `version` (409 `StaleVersionException`), then calls exactly one domain method and saves once;
  - the `Claim` aggregate still owns every rule, and role checks are repeated in the service as defence in depth;
  - submission takes the claimant id, market and currency from the database; client-supplied `marketCode`, `currencyCode` and `claimantId` are ignored;
  - the reference uses `ClaimReferenceWriter` with the bounded retry.
- **Cross-module lookups:** `IUserDirectory` (SharedKernel interface, Identity implementation), as planned in §3. It returns names, roles, markets and active status only, never email or password data.
- **Domain events:** recorded by the same `Claim` methods after all guards pass, so a failed action raises nothing:
  - `ClaimSubmitted` (submit only);
  - `ClaimAssigned` (with `previousOfficerId` on reassignment);
  - `ClaimStatusChanged` (every transition);
  - `ClaimDecisionMade` (claimant-facing explanation and decimal-string amount only).
- **Outbox:** `AppDbContext.SaveChanges[Async]` converts pending events into `OutboxMessages` (the §9 envelope: eventId, eventType, schemaVersion, occurredAt, market, claimId, claimNumber, actor, data) inside the same save. On failure it detaches the staged rows. On success it clears the events. Seeded history raises no events. **Rows are persisted only: `ProcessedAt` stays NULL and nothing is published to Kafka.**
- **Responses:**
  - claim responses add a **staff-only `claimant` field**;
  - lists return `{ items, page, pageSize, totalCount }`;
  - submission returns **201 + Location**;
  - activities follow the §8.2 DTO (claimant: Public only, actor `You` / `Claims team`, no userId, fullName or visibility);
  - claimants get 400 for `assignedTo`;
  - search by claimant name is staff-only.
- **ProblemDetails mapping added:** `RequestValidationException` → 400 with an `errors` map; `ResourceNotFoundException` → 404; inactive account mid-token → 401; JSON errors → 400.

**Challenges (Claude Code):**
- An `await` inside a lambda in a test, and nullability warnings, caused a compile error. The first test run after it therefore used stale API test binaries, and I discarded those results.
- One wrong test expectation: six actions give version 6, not 7.
- A bug in the live-verification script (return arity).
- All were fixed. No production-code defects were found by the tests.

**Verification (actually run):**
- `dotnet build`: 0 warnings, 0 errors. EF reports no pending model changes, so no migration was needed.
- **`dotnet test`: 167 passed, 0 failed** (117 domain, 50 integration; was 144). The concurrency test was stable across 3 consecutive full runs. New coverage:
  - submission (valid and 7 invalid shapes, persisting nothing);
  - the full lifecycle to settlement;
  - rejection, and no actions after a final decision;
  - withdrawal by the owner only;
  - claimant isolation;
  - cross-market 404/403/400;
  - role policies;
  - assignment and reassignment rules;
  - parallel assignment (one 200, one 409, one audit row, one `ClaimAssigned`);
  - stale version and missing version;
  - invalid transitions and rule violations leaving (version, activities, outbox) unchanged;
  - claimant redaction;
  - search, filters and paging;
  - domain events, and payloads without internal notes;
  - no outbox rows from seeding, and none from a failed concurrent save.
- **Live run** (a separate instance on port 5199 with a scratch database and throwaway secrets; the author's API on 5186 and `claims.db` were untouched):
  - **Lifecycle:** submit 201 (v1, SGD `"3200.50"`) → assign 200 (v2) → request information 200 (v3) → respond 200 (v4) → approve `"3000.00"` 200 (v5) → settle 200 (v6).
  - The claimant trail showed `You` / `Claims team` only, with no internal note and no staff ids or names.
  - **Rejection:** manager assigned to Marcus Lim 200 → reject 200 → claimant withdraw 409; the claimant sees the decision explanation.
  - **Access:** claimant2 on claimant.sg's claim 404 (activities 404); officer.my on an SG claim 404; manager.north on an SG claim 404; officer.my `?market=SG` 403; a claimant approving 403. claimant2's list returned 4 claims, all theirs; manager.north's list covered AU and HK only.
  - **Concurrency:** two simultaneous assignments with version 1 gave 200 and 409; a stale version gave 409.
  - **Outbox:** ClaimSubmitted 3, ClaimAssigned 3, ClaimStatusChanged 8, ClaimDecisionMade 2. That matches the successful actions exactly. No rows contain the internal-note marker, and all 16 are unpublished (`ProcessedAt` NULL).

- **Author's review / changes:** Pending milestone 2 review. No commits made.
> **Later update (editorial cross-reference, added at final review):** the endpoint placement and the contract additions marked pending here were approved as D29–D33 in "Milestone 2 review". Committed in `f9c8b78`.

### 2026-11-27: Milestone 2 review — approvals, final verification and sign-off
- **Author-submitted prompt (abridged):**
  > "I have reviewed the Milestone 2 completion report. Approved decisions 1–9 … Final verification: pagination maximum; filtering/search/pagination never bypass ownership or market restrictions; claimant-facing responses expose no internal notes or staff identities; every mutation produces audit entries and outbox events atomically; failures and conflicts leave no orphans; build, test, frontend unchanged, nothing sensitive tracked … Include the outstanding Milestone 1 journal sign-off without rewriting or fabricating historical entries."

**Author decisions (approved), recorded as D29–D33:**
1. The Claims endpoints stay in the API host, and the Claims module stays independent of ASP.NET Core (D29).
2. The staff-only `claimant` field, provided claimant-facing responses expose no unnecessary personal information (D30).
3. The paginated list response (D31).
4. 201 Created with `Location` on submission (D31).
5. `assignedTo` = `me` / `unassigned` / officer id, subject to access-scope validation (D31).
6. Outbox persistence in milestone 2; dispatch and Kafka publishing in milestone 5 (D32).
7. `ClaimSubmitted` is the only creation event, and `ClaimStatusChanged` covers transitions between existing states (D33).
8. **Claude Code recommendation deferred by the author:** the activity sequence number is deferred beyond the MVP. The same-timestamp ordering limitation is documented (§11.1).
9. **Limitation accepted by the author:** the SQLite ASCII-only case-insensitive search limitation (§11.1).

**Milestone 1 sign-off entry:** the entry "Milestone 1 sign-off — authentication verified manually and automatically" was written earlier, and was staged but missing from commit `30c355d`. It remains in the file **unchanged**; nothing historical was rewritten.

**Claude Code work in this step (verification only; no production-code changes and no new features):**
- Added 4 integration tests (`ClaimsScopeAndAtomicityTests`):
  1. **Scope:** filters, search and paging can't widen scope. A claimant searching another claimant's reference or name gets 0 results; `?market=MY` gets 403; `assignedTo` gets 400. MY and HK/AU staff searching SG names, references or SG officers get no SG claims. Page-by-page results match the full list. `pageSize=100` gives 200, while `pageSize=101` and `page=0` give 400.
  2. **Claimant-facing responses** (list, detail, activities) contain no staff names, no `assignedOfficer`/`claimant` fields, no seeded internal-note text and no officer GUID.
  3. **Per-command audit and outbox deltas**, checked exactly:
     - submit +1 activity / `ClaimSubmitted`;
     - assign +1 / `ClaimAssigned` + `ClaimStatusChanged`;
     - reassign +1 / `ClaimAssigned`;
     - request-information and respond +1 / `ClaimStatusChanged`;
     - approve with notes +2 / `ClaimStatusChanged` + `ClaimDecisionMade`;
     - settle +1 / `ClaimStatusChanged`;
     - reject +1 / `ClaimStatusChanged` + `ClaimDecisionMade`;
     - withdraw +1 / `ClaimStatusChanged`.

     Each command also increments the version by exactly 1.
  4. **Atomicity:** a save that fails inside the transaction (a foreign-key violation from a non-existent officer) persists no claim change, activity or outbox row, and detaches the staged outbox rows.
- Earlier milestone 2 tests already cover concurrency conflicts leaving one audit row and one event, stale versions and invalid transitions leaving the database unchanged, and redaction of claimant activities.
- Documentation: ARCHITECTURE.md (D29–D33, §10 note marked approved, §9 status, new §11.1 "Known limitations") and README (pagination, atomic audit/outbox, limitations).

**Verification (actually run):**
- `dotnet build`: 0 warnings, 0 errors.
- **`dotnet test`: 171 passed, 0 failed** (117 domain, 54 integration).
- **Repository:** frontend unchanged; no `*.db`, `bin`/`obj`, `node_modules` or `dist` files tracked or waiting to be committed; no secret values found.

- **Status:** Milestone 2 is ready for the author's commit. No commits were made by Claude Code, and milestone 3 has not started.

### 2026-11-27: Milestone 3 — reporting, analytics and backend verification
- **Author-submitted prompt (abridged):**
  > "Act as a Senior ASP.NET Core Software Engineer with experience in insurance claims management and financial reporting systems … implement Milestone 3: Reporting, Analytics and Backend Verification."

  It had nine sections:
  1. A Reporting module with read-only queries, database-level aggregation, and no new infrastructure.
  2. A claims summary.
  3. Financial exposure per D24, with exact decimals, decimal strings, per market and currency, and zero values.
  4. Officer workload: current assignee, zero-claim officers, unassigned claims separately.
  5. Team performance "specified in ARCHITECTURE.md", with no fabricated data and limitations reported.
  6. Security and market access.
  7. API contracts.
  8. Tests.
  9. Live verification and independent reconciliation.

  **The prompt's own rule:** "The approved architecture is authoritative … Report material conflicts rather than silently changing the architecture."

**Conflicts identified (Claude Code) and how I handled them, without changing the architecture:**

| Prompt asks for | Approved architecture | Handling |
|---|---|---|
| A "claims summary" endpoint | §8.3 `GET /reports/dashboard` | Implemented on the approved route, adding `totalClaims` and `unassignedClaims` (additive fields) |
| "Team performance metrics specified in ARCHITECTURE.md" | §8.3 specifies **none** | **Not implemented.** Proposal below, for the author's decision |
| Officer access "per the approved role-access matrix" | §8.3: reporting is **Manager only** | Officers get 403 |
| Workload "completed claims where applicable" | §8.3 workload = open counts by status + oldest open age | Not included. Attributing completed claims to the *current* assignee would misstate who completed them (see the proposal) |

**Claude Code implementation choices:**
- **Module:** a new `ClaimsPlatform.Modules.Reporting` project, referencing SharedKernel and Claims (entity types only, one direction). It has no ASP.NET Core reference; endpoints are in the API host, following the D29 pattern.
- **Data access:** the shared `DbContext` with `AsNoTracking`. **Database-level aggregation:** one `GroupBy(market, status)` query with `Count` and `Sum(ClaimedAmount)`/`Sum(ApprovedAmount)`, which translate to EF's exact `ef_sum`. The three exposure figures are combined in C# `decimal`. No caching.
- **Definitions** (all per market and currency; markets with no data return zeros):
  - **Exposure (D24):** open = Σ claimed (Submitted, UnderReview, PendingInformation); approved unpaid = Σ **approved** amount (Approved); combined = open + approved. Settled, Rejected and Withdrawn are excluded.
  - **Dashboard:** total = all claims; outstanding = open + Approved; unassigned = Submitted with no officer; the distribution lists all 7 statuses.
  - **Workload:** active = UnderReview + PendingInformation + Approved, by current assignee. Every active officer in scope is listed, including those with zero claims. Unassigned claims are reported per market. Oldest active submission time and age in whole days.
  - Every response includes `generatedAt` in UTC.

**Team performance proposal (not implemented; awaiting the author):**
- **Accurate data source:** `ClaimActivities` already records who performed each action and when.
  - Claims approved or rejected by an officer = the `ActorUserId` on `Approved`/`Rejected` activities.
  - Claims settled = the actor on `Settled` activities.
  - Resolution duration = from `Submitted` to the decision, measured from activity timestamps.

  This gives exact historical attribution, unlike the current assignee.
- **Simplest form:** `GET /reports/performance?market=&from=&to=` (Manager only). Per officer: decisions approved, decisions rejected, settlements, and median and mean days from submission to decision, plus market-level totals.
- **No rankings, SLAs or targets.**
- **Caveats:**
  - durations are computed in memory over activity rows, which is fine at MVP scale;
  - seeded history uses synthetic timestamps, so seeded durations are illustrative only.

**Defect found and fixed (Claude Code):**
- **The bug:** milestone 2 API timestamps were serialised **without `Z`** (for example `"2026-10-10T03:22:00"`), because SQLite returns `DateTime` with `Kind = Unspecified`. Clients would have shifted every time by their own UTC offset. A new reporting test caught an 8-hour shift on this UTC+8 machine.
- **The fix:** a `ConfigureConventions` UTC value converter for every `DateTime`/`DateTime?`. The stored format is unchanged; EF reports no model changes and no migration was needed.
- **Regression test:** `UtcTimestampTests` checks the raw claim, activity and report timestamp strings.
- **Lesson:** the milestone 2 tests compared timestamps only with each other and never checked the serialised format.

**Verification (actually run):**
- `dotnet build`: 0 warnings, 0 errors.
- **`dotnet test`: 183 passed, 0 failed** (117 domain, 66 integration; was 171), on 2 consecutive runs. New tests cover:
  - exposure for SG, MY, TH and ID matching hand-reconciled seed figures;
  - an independent in-memory decimal reconciliation;
  - approved amount (not claimed) used for approved unpaid liability; terminal claims excluded; combined = open + approved;
  - dashboard count consistency (the distribution sums to the total; outstanding = 4 statuses);
  - manager.north limited to HK and AU (6 claims, HK 154600.00, AU 22650.00);
  - workload by current assignee (Priya 1/1/1 = 3, Marcus 1 after reassignment, rejected and settled excluded; SG unassigned 2);
  - access: 401 without a token, 403 for claimant and officer, 403 for an unauthorised market, 400 for an unsupported one, problem+json responses;
  - no aggregate leakage (no SG, MY, TH or ID values, staff names, internal notes or emails in manager.north's reports);
  - lifecycle consistency, with an exact snapshot after each of submit, assign, reassign, approve, settle, reject and withdraw;
  - 0.10 + 0.20 adding to exactly +0.30 in the AU exposure;
  - HK with all claims withdrawn reporting `"0.00"` HKD with zero counts, and a zero-workload officer still listed;
  - UTC `Z` timestamps.
- **Live run** (an isolated instance on port 5199 with a scratch database and throwaway secrets; the author's API and `claims.db` untouched):
  - **Dashboard (manager.sea):** total 18, outstanding 13, unassigned 4, distribution Submitted 4 / UnderReview 4 / PendingInformation 2 / Approved 3 / Settled 2 / Rejected 2 / Withdrawn 1.
  - **Exposure:** SG SGD 40770.75 / 58500.00 / 99270.75; ID IDR 28500000.00 / 132000000.00 / 160500000.00; MY MYR 15550.00 / 80000.00 / 95550.00; TH THB 380500.00 / 0.00 / 380500.00.
  - **Independent reconciliation:** raw TEXT amounts read straight from SQLite and summed with Python `Decimal` **matched all 4 markets** and all status counts.
  - **Workload (SG):** Priya 3 (1/1/1), Marcus 1, unassigned SG 2. This matched an independent query by current assignee.
  - **Access:** claimant 403, officer 403, manager.north `?market=SG` 403, `?market=XX` 400, unauthenticated 401; manager.north saw HK and AU only (total 6).
  - **Lifecycle:**

    | Step | Total | Unassigned | Open (SGD) | Approved unpaid (SGD) | Priya / Marcus |
    |---|---|---|---|---|---|
    | Start | 9 | 2 | 40770.75 | 58500.00 | 3 / 1 |
    | Submit 1000.00 | 10 | 3 | 41770.75 | 58500.00 | 3 / 1 |
    | Assign to Priya | 10 | 2 | 41770.75 | 58500.00 | 4 / 1 |
    | Reassign to Marcus | 10 | 2 | 41770.75 | 58500.00 | 3 / 2 |
    | Approve 900.00 | 10 | 2 | 40770.75 | 59400.00 | 3 / 2 |
    | Settle | 10 | 2 | 40770.75 | 58500.00 | 3 / 1 |

  The existing authentication and claims workflows (login, submit, assign, approve, settle) worked in the same run.

- **Author's review / changes:** Pending milestone 3 review. No commits made; frontend integration not started.
> **Later update (editorial cross-reference, added at final review):** the team-performance proposal was approved and implemented as D35, the additive fields and the UTC fix were approved as D34 ("Milestone 3 refinement"), and officer report access was approved as D36. Committed in `4725827`.

### 2026-11-27: Milestone 3 refinement — historical performance endpoint and staff-visibility review
- **Author-submitted prompt (abridged):**
  > "Approve: dashboard totalClaims/unassignedClaims, exposure counts, exclusion of completed claims from workload, UTC converter fix, existing reporting architecture … The original assessment explicitly requires visibility into team workload and performance. Therefore, I approve a minimal historical performance endpoint … GET /api/reports/performance?market=&from=&to= … Manager-only … ClaimActivities as the authoritative source … Review whether the Manager-only policy leaves a requirement gap; propose the smallest secure solution; do not broaden permissions."

**Author decisions:**
- Approved: the milestone 3 additions and the UTC fix (recorded as D34).
- **Approved and implemented: the historical performance endpoint (D35), adopting Claude Code's proposal from the previous entry, with these author requirements:**
  - attribution to the actual actor;
  - manager settlements reported explicitly;
  - a UTC window with `from` inclusive and `to` exclusive, validated;
  - null durations when there are none;
  - market restrictions;
  - no rankings, targets or SLAs;
  - synthetic seed durations documented;
  - no migrations or packages.

**Claude Code implementation choices:**
- **Location:** `ReportingService.PerformanceAsync` plus `GET /api/reports/performance` in `ReportingEndpoints`, Manager policy.
- **Query:** activities are joined to scoped claims in the database. Counts are grouped by actor, role and action in the database. Decision rows (actor, occurredAt, submittedAt) are filtered in the database, and mean and median days are computed in C#, rounded to 2 decimals.
- **Attribution:**
  - officer metrics include only `actorRole = ClaimsOfficer`;
  - manager settlements go in a separate `managerSettlements[]`;
  - officers who acted on in-scope claims but are no longer active are still credited.
- **Dates:** ISO 8601; values without an offset are assumed UTC; `from >= to` or an unparseable value gives a field-level 400.
- **Response:** ids and full names only. `notes` explains the attribution, the window and that seeded durations are synthetic.

**Staff-visibility review (Claude Code finding, pending the author's decision):**
- **The gap:** reporting is Manager-only, so officers have no team workload or performance view. They do have their own queue via `/api/claims?assignedTo=me`.
- **Smallest secure option:** allow `ClaimsOfficer` on `/reports/workload` and `/reports/performance`, scoped to their single home market, and keep `/reports/dashboard` and `/reports/exposure` (financial) Manager-only.
- Documented in §8.3 as a proposal. **Permissions unchanged.**
> **Later update (editorial cross-reference, added at final review):** approved as D36 in the next entry.

**Verification (actually run):**
- `dotnet build`: 0 warnings, 0 errors. No migration (model unchanged) and no new packages.
- **`dotnet test`: 190 passed, 0 failed** (117 domain, 73 integration; was 183). The 7 new tests cover:
  - seed attribution: Priya 2 approvals and 1 settlement; Marcus 1 rejection; no manager settlements;
  - durations matching an independent calculation from the audit rows;
  - reassignment from Priya to Marcus, then Marcus approving, crediting Marcus only (Priya 0 with null durations);
  - a manager settlement appearing as Sarah Koh = 1 and not counted for any officer;
  - the exclusive `to` boundary;
  - 4 invalid-window cases returning 400 problem+json;
  - officers with no actions (HK and AU before 2026) listed with zeros and nulls;
  - manager.north's history (Olivia 1/1/0, Kelvin 1/0/1) with no other-market leakage;
  - market 403/400, officer 403, claimant 403, unauthenticated 401.
- **Live run** (an isolated instance on port 5199 with a scratch database and throwaway secrets; the author's database untouched):
  - **Seeded history (manager.sea):** Rizky 2/0/1, Farah 1/0/0, Marcus 0/1/0, Priya 2/0/1, Nattapong 0/1/0. Mean and median were 2.38 days for everyone, which **confirms the synthetic seed offsets**.
  - **Independent reconciliation** of every officer row (counts, mean and median) from raw SQLite audit rows with Python `statistics`: **match**.
  - **Live lifecycle** (assign Priya → reassign Marcus → Marcus approves → manager settles): Marcus 1 approval, Priya 0 with null durations, managerSettlements Sarah Koh 1.
  - **Validation and access:** `from >= to` 400, bad date 400, manager.north `?market=SG` 403, officer 403, claimant 403, unauthenticated 401; manager.north saw Olivia Bennett and Kelvin Cheung only.
- **Frontend:** unchanged.

- **Status:** Milestone 3 is ready for the author's commit. No commits were made, and milestone 4 has not started.

### 2026-11-27: Officer reporting permissions (D36) and Milestone 3 sign-off
- **Author-submitted prompt (abridged):** "I approve the Milestone 3 implementation and the proposed officer reporting permissions. Allow ClaimsOfficer users to access /api/reports/workload and /api/reports/performance, strictly restricted to their home market. Keep dashboard and exposure Manager-only. Reuse existing authorisation and market-scoping mechanisms … Timebox 5 minutes."
- **Author decisions:** the Milestone 3 implementation is approved. **The Claude Code's staff-visibility proposal is approved as D36.**
- **Claude Code implementation:**
  - workload and performance moved from the `Manager` policy to the existing `Staff` policy; dashboard and exposure keep `Manager`;
  - `ReportingService.ResolveMarkets` accepts officers only for those two reports;
  - no new scoping logic: an officer's `MarketAccessScope` already contains only their home market, so the existing §4.5 filter gives 403 for another market and 400 for an unknown one;
  - no reporting logic was duplicated.
- **Tests:**
  - updated the access test to cover all 4 report paths for unauthenticated (401), claimant (403) and other-market manager (403/400) requests;
  - the performance test now checks officer cross-market 403;
  - new test `Officers_get_home_market_workload_and_performance_but_no_financial_reports`:
    - officer.sg gets 403 on dashboard and exposure, even with `?market=SG`;
    - workload and performance return SG only, with 200 for `?market=SG`, 403 for `?market=MY` and 400 for `?market=XX`;
    - no other-market names, codes, emails or exposure figures appear;
    - officer.my sees MY and Farah Aziz only.
- **Verification (actually run):** `dotnet build` with 0 warnings and 0 errors; **`dotnet test`: 191 passed, 0 failed** (117 domain, 74 integration). Frontend unchanged.
- **Status:** Milestone 3 is ready for the author's commit. No commits were made, and milestone 4 has not started.

### 2026-11-27: Milestone 4 — frontend and backend integration
- **Author-submitted prompt (abridged):**
  > "Act as a Senior Angular and ASP.NET Core Full-Stack Engineer … implement Milestone 4: Frontend and Backend Integration. The backend is the authoritative source … Preserve the existing approved frontend visual design."

  It had nine sections:
  1. Typed API services and a central base URL (`http://localhost:5186`); GUIDs and decimal strings; no frontend business logic.
  2. Real login, `/me`, JWT interceptor, session restore, logout, expiry, guards, 401/403 handling; remove the persona switcher; document the token-storage trade-offs.
  3. The claimant portal.
  4. The officer portal, including team workload and performance.
  5. The manager portal: reports, disclaimers, assignment; never cross-currency totals.
  6. Resolve all documented contract mismatches.
  7. Loading, empty and error states; explicit 409 handling with no silent retry; duplicate-submit prevention.
  8. Remove mock runtime dependencies.
  9. Verification. If browser automation is unavailable, say exactly what was and wasn't verified.

  Priority order: P0 auth → P1 lifecycle → P2 manager → P3 polish. No commits.

**Claude Code implementation choices:**
- **Data layer:**
  - `core/models.ts` rewritten to mirror the backend DTOs;
  - `core/api/` holds `ClaimsApi`, `ReportsApi`, `ReferenceApi` (cached markets, officer directory) and `toApiError` (ProblemDetails → user-safe message, field errors and a 409 flag);
  - `src/environments/environment.ts` holds the single API base URL.
- **Authentication:**
  - `AuthState` (signals + `sessionStorage`, with no `HttpClient`, to avoid a dependency cycle with the interceptor);
  - `AuthService` (login, `restore()` via `provideAppInitializer` and `/me`, logout, an expiry timer);
  - a functional `authInterceptor` (bearer token only for the API origin; a 401 outside login clears the session and redirects to `/login?reason=expired`);
  - `roleGuard`/`guestGuard`.
  - The trade-offs are documented in §8.5: this is **not production-grade**, and the production recommendation is an HttpOnly cookie or a backend-for-frontend.
- **Removed:** `core/mock/*`, `demo-session.service.ts`, the "View as" persona switcher, and the prototype toasts and simulated mutations. The login page lists demo account *emails* only (they pre-fill the field); no passwords are in source.
- **Screens** (visual design preserved, reusing the existing CSS; only alert, field-error, pager and disabled-button styles added):
  - **Claimant:** dashboard (paged list, action-required banners, counts from backend totals); submission (field-level 400s; market and currency shown from the account, never sent); detail (stepper, information-request response, withdrawal with confirmation, decision and settlement card, server-redacted timeline).
  - **Officer:** dashboard (own queue + home-market workload); queue (market, status, assignment, search, paging); assessment (self-assign, request information, approve with a claimant-facing explanation separate from internal notes, reject, settle; panels shown from role, assignment and status as hints only); team page (workload + performance for the home market).
  - **Manager:** dashboard (`/reports/dashboard` + `/reports/exposure` per market and currency, with the backend's disclaimer text); assign/reassign (officer directory filtered by the claim's market); workload & performance page (snapshot vs history clearly separated; date-range filter; manager settlements shown separately; the backend's notes, including the synthetic-durations disclaimer).
- **Concurrency and errors:**
  - every command sends `version`;
  - a 409 shows "This claim was updated by another action … Review them before trying again" and reloads the claim and timeline, with **no automatic retry**;
  - 403 and 404 also reload;
  - buttons are disabled while a request is in flight;
  - a status-0 network failure shows "Cannot reach the server"; there's no mock fallback.
- **Contract mismatches resolved on the frontend** (backend unchanged): GUIDs; `market{code,name}`; `assignedOfficer`/`claimant` objects; `version`; the separate activities endpoint; the actor object (`displayName` rendered); the paged list; actual report field names; UTC timestamps rendered with `DatePipe`; and backend figures used everywhere.
- **No new dependencies.** `FormsModule` comes from the already-installed `@angular/forms`.

**Challenges:**
- zsh glob expansion broke Claude Code's first leftover-scan command; re-run with quoted patterns.
- `incidentDate` was sent as `""` when empty, which would cause a JSON binding error; it now sends `null`, so the backend returns a field-level 400.
- Claude Code had first hard-coded the exposure disclaimer; changed it to display the backend's `/reports/exposure` disclaimer.

**Verification (actually run):**
- `npx ng build` (production): **succeeded with no warnings** (initial bundle 317 kB raw / 86 kB transferred).
- **Frontend tests: none exist.** The project has no test target or test runner (generated with `--skip-tests`); adding one is a decision for the author.
- `dotnet build` with 0 warnings; **`dotnet test`: 191 passed, 0 failed** (backend unchanged).
- **HTTP contract replay** (`contract.py`) against an isolated API (port 5199, scratch database, throwaway secrets), using the Angular services' exact paths, bodies and `Origin: http://localhost:4200`:
  - CORS preflights allowed the origin and the `Authorization` header;
  - login 200, `/me` 200, wrong password 401, invalid token 401, no token 401;
  - submit 201 (SG/SGD, `"1875.40"`, no officer field for the claimant);
  - officer search found the claim → self-assign → request information → claimant respond;
  - approve with a **stale version gave 409** ("version 4, request used 3"); approve `"1800.005"` gave 400 with the `approvedAmount` field error; approve after reload 200; settle 200;
  - the claimant saw Settled, `"1800.00"` and the explanation, with timeline actors "You"/"Claims team" and no internal-note leak;
  - manager dashboard, exposure, workload, performance and officer directory all 200;
  - assign + reassign 200; the unassigned SG count went 2 → 3 (submit) → 2 (assign), so reports refresh;
  - officer workload and performance 200, officer dashboard 403; cross-claimant 404, cross-market 404/403; claimant reporting 403;
  - **every response matched the TypeScript interface fields (0 shape problems).**
- `ng serve` (port 4201): `/`, `/login`, `/claimant`, `/claimant/claims/new`, `/staff`, `/staff/queue`, `/staff/team` and `/staff/claims/{id}` served 200 (SPA shell).
- **Not verified:** **no browser automation was available**, so no UI was clicked or rendered by Claude Code. Guard redirects, interceptor sign-out, the expiry timer, conflict banners, loading and empty states, responsive layout and visual fidelity **require the author's manual browser verification** (checklist in the completion report).

- **Author's review / changes:** Pending milestone 4 review. No commits made, and milestone 5 has not started.
> **Later update (editorial cross-reference, added at final review):** accepted by the author's manual browser checklist (21/21) in the next entry. Committed in `e87fa8d`.

### 2026-11-27: Milestone 4 — manual browser acceptance (performed by the author)
- **Context:** Claude Code had no browser automation during milestone 4, so UI behaviour was left for the author's manual verification. The author ran a manual acceptance checklist before committing.
- **Result reported by the author: 21/21 checks passed.** Recorded exactly as reported; Claude Code did not perform or observe these checks.

| Area | Account | Check | Author's result |
|---|---|---|---|
| Claimant portal | `claimant.sg@demo.local` | Login and verify navigation | ✔ Passed |
| | | Submit a new claim | ✔ Passed |
| | | View claim details and status | ✔ Passed |
| | | Respond to an information request | ✔ Passed |
| | | View approval and settlement | ✔ Passed |
| Officer portal | `officer.sg@demo.local` | Login and view incoming claims | ✔ Passed |
| | | Find and self-assign the new claim | ✔ Passed |
| | | Request additional information | ✔ Passed |
| | | Approve the claim | ✔ Passed |
| | | Settle the claim | ✔ Passed |
| | | View team workload and performance | ✔ Passed |
| Manager portal | `manager.sea@demo.local` | Login and view dashboard | ✔ Passed |
| | | Verify market filtering | ✔ Passed |
| | | Verify exposure is separated by currency | ✔ Passed |
| | | View workload and performance | ✔ Passed |
| | | Assign or reassign an eligible claim | ✔ Passed |
| Security and usability | — | Verify logout and protected routes | ✔ Passed |
| | | Verify session restoration after refresh | ✔ Passed |
| | | Verify wrong-role navigation is blocked | ✔ Passed |
| | | Verify stale-version conflict handling | ✔ Passed |
| | | Check desktop and mobile layouts | ✔ Passed |

- **Coverage this closes:** together with Claude Code's automated evidence (Angular production build, 191 backend tests, the HTTP contract replay with 0 shape mismatches), this covers the UI items left open in milestone 4: guards, session restore, logout, conflict handling, the end-to-end lifecycle and layouts.
- **Not covered by this checklist** (reported, not assumed):
  - backend-unavailable messaging;
  - token-expiry sign-out via the timer;
  - the absence of frontend unit tests (still an open decision).
- **Status:** Milestone 4 accepted by the author's manual testing. Ready for the author's commit. No commits made by Claude Code.

### 2026-11-27: Retrospective addendum — prompts made before this journal existed
- **Why this entry:** the journal was created after the first planning exchanges. The final review found those earlier prompts weren't recorded.
- **Source:** reconstructed from the same working session's conversation. These are summaries of prompts that actually happened, not new decisions.
- **Placement:** appended here, rather than inserted, so the existing chronology is untouched.

**Prompts and outcomes, in order:**

1. **Initial brief (author-submitted):**
   > "Act as a Senior Software Architect … Insurance Claims Management Platform … modular monolith … REST … Kafka event contracts … role-based authorization … audit history … six APAC markets … decimal types … Present your architecture and wait for my approval … Do not overengineer."
   - **Claude Code:** proposed entities, schema, lifecycle, endpoints, folder structure, rules and the plan, and asked four questions.
2. **Author decisions:**
   - SG, MY, HK, AU, TH, ID as configurable demo markets (assumptions, not official);
   - JWT with seeded fictional users, three roles, backend enforcement;
   - Kafka limited to contracts + outbox at first;
   - .NET 10 LTS, verifying the SDK before generating anything;
   - update the architecture documentation.
   - **Claude Code:** found that no .NET SDK was installed and gave installation guidance; wrote `docs/ARCHITECTURE.md`.
3. **Additional requirement (author): multi-market support.**
   - A market on users and claims; officers limited to their market; managers across authorised markets; market filters on reports; market-code validation; no hard-coded market logic.
   - **Claude Code:** added config-driven markets, `UserMarketAccess` and the filter semantics. It also proposed replacing the Team entity with market scope, later approved as D14.
4. **Author instruction:** remind the author to update this journal after significant decisions, never fabricating entries or recording unapproved decisions. This was saved as a Claude Code working preference (memory).
5. **Author request:** create the project structure inside the working directory, organised into backend, frontend, docs, tests and journal folders.
   - **Claude Code:** verified the working directory, created the folder skeleton, and noted that the SDK was still missing.
6. **Author request: restructure as frontend-only.**
   - **Claude Code:** found that a partially built backend had appeared, with most source files missing, and recommended a snapshot before any removal.
   - The author **overrode** the frontend-only direction and returned the project to the architecture phase. That is the first dated entry in this journal.

### 2026-11-27: Milestone 5 — asynchronous event publishing, final verification and submission readiness
- **Author-submitted prompt (abridged):**
  > "Act as a Senior Software Engineer specialising in distributed systems … implement the final milestone: Asynchronous Event Publishing, Final Verification and Submission Readiness."

  It had eight sections:
  1. A background dispatcher: bounded batches, mark only after success, bounded retry, graceful shutdown, no sensitive logs; at-least-once semantics documented.
  2. A minimal Kafka publisher, with the dependency pinned and ARM64 compatibility checked; credentials outside source; claimId key; an explicit disable option; runnable without Kafka; **no logging publisher presented as Kafka delivery**; no infrastructure without approval.
  3. Tests, clearly separating real-Kafka checks from fake-publisher ones.
  4. Full regression.
  5. A self-sufficient README.
  6. Final architecture documentation.
  7. Journal completeness, with no fabrication.
  8. Repository hygiene, including a history scan.

  No commits.

**Claude Code implementation choices (D38):**
- **Environment check first:** no Docker, Kafka install or listener on port 9092. `Confluent.Kafka` **2.16.0** (latest stable) was pinned; its bundled `librdkafka.redist` includes `osx-arm64`.
- **`Infrastructure/Messaging`:**
  - **`MessagingOptions`:** `Provider` None/Kafka, plus dispatcher and Kafka settings. Extra librdkafka settings come from user-secrets or environment variables only.
  - **`KafkaIntegrationEventPublisher`:** `acks=all`, idempotent producer, key = claimId, the stored envelope unchanged, headers eventId/eventType/schemaVersion; it waits for the delivery report.
  - **`OutboxProcessor`:**
    - bounded batch, oldest first;
    - marks `ProcessedAt` only after acknowledgement;
    - on failure records `Attempts`/`LastError` and stops the pass, to preserve order;
    - logs ids and types only.
  - **`OutboxDispatcher`:** a BackgroundService that drains full batches, uses `NextDelay` exponential backoff capped at 300 s, and honours cancellation.
- **Default `Provider=None`:** no publisher or dispatcher is registered, events are retained, and the startup log says "Outbox dispatch DISABLED … NOT published". There is no logging publisher, as the author required, which supersedes the D9 wording.

**Bug found by the tests and fixed (Claude Code):**
- **The bug:** I registered `OutboxProcessor` unconditionally. Development DI validation then failed at startup, because no publisher exists with `Provider=None`. **The API would not have started with the default configuration.**
- **How it was caught:** two existing Development-environment tests failed.
- **The fix:** register the processor only together with the Kafka publisher; the tests register their own.

**Documentation:**
- **README rewritten for assessors:** overview, features, pinned stack, prerequisites, secrets, backend/DB/seed, frontend, demo accounts, URLs, the demo walkthrough, an API summary, tests, Kafka setup and outage behaviour, limitations. Every referenced path, profile and tag was checked to exist.
- **ARCHITECTURE.md:**
  - status updated (it was still stale at milestone 1);
  - new §0 with system-context and component diagrams, the role/market access matrix, and synchronous vs asynchronous operations;
  - D38;
  - §9 rewritten to the final flow and configuration, removing the stale "logging publisher is the default";
  - new §9.1 delivery guarantees;
  - new §15 security trade-offs, scalability and *recommendations* (labelled as not implemented);
  - roadmap row 5.
- **CLAUDE.md:** messaging rules updated.

**Verification (actually run):**
- `dotnet restore` (up to date), `dotnet build` (0 warnings).
- **`dotnet test`: 201 passed, 0 failed** (117 domain, 84 integration; was 191), on 2 consecutive runs. The 10 new tests:

  | Test | What it checks | Publisher used |
  |---|---|---|
  | Publishes in order | `eventId` = row id, key = claimId, decimal string kept, `ProcessedAt` set only after success, no re-send of processed rows | **Fake** |
  | Failure then retry | Failure leaves rows pending, records Attempts/LastError and stops the pass; the retry then publishes both in the original order | **Fake** |
  | Cancellation | A cancelled publish stops promptly, the row stays pending, and Attempts stays 0 | **Fake** |
  | Backoff (5 cases) | Exponential, capped at 300 s | n/a |
  | Hosted dispatcher | Publishes submit + assign + status changes + decision in the background; `ProcessedAt` set; host shutdown in under 10 s | **Fake** |
  | Kafka unavailable | Claim submit 201; processing fails with `ProduceException`; the row stays pending | **Real `KafkaIntegrationEventPublisher`** against unreachable `127.0.0.1:1` |

- **Frontend:** `npm ci` OK; `ng build` (production) OK (317 kB initial / 86 kB transferred). **No frontend unit tests exist.**
- **Live runs** (isolated API on port 5199, scratch database, throwaway secrets; the author's API and `claims.db` untouched):
  1. **Default config:** health OK; submit 201; the outbox row stays pending with 0 attempts; the log shows dispatch **DISABLED … NOT published**.
  2. **`Provider=Kafka`, dispatcher on, broker `127.0.0.1:1`:** submit 201; the log shows dispatch ENABLED, the dispatcher started, and "publish failed … attempt 1", then "… attempt 2" after backoff; `LastError` = "ProduceException: Local: Message timed out"; the row stays pending; on shutdown, "dispatcher stopped; unpublished events remain in the outbox".
- **NOT verified:**
  - delivery to a running Kafka broker;
  - a real consumer receiving messages;
  - publishing after a broker recovers.

  **No broker or Docker was available, and no infrastructure was installed without approval.**
- **Repository hygiene:**
  - no `*.db`/WAL/SHM, `bin`/`obj`, `node_modules`, `dist`, `.angular`, `secrets.json` or `.env` files tracked or pending; all git-ignored;
  - **history scan of all 8 commits** (counts only, no values printed): 0 JWT-like tokens, 0 literal signing keys, 0 literal demo passwords, 0 private keys, 0 database or secrets files ever committed;
  - `git diff --check` clean.
  - Reminder: part of an *earlier* local JWT key was once printed into the conversation (not git), and the author rotated it at the time.
- **Human verification on record:** the author's milestone 4 manual acceptance, 21/21 (see that entry). No new manual browser checks were run by Claude Code.

- **Status:** submission-ready, pending the author's final approval and commit. No commits were made by Claude Code.
> **Later update (editorial cross-reference, added at final review):** approved by the author in "Final submission-readiness review". Committed in `02d96bc`.

### 2026-11-27: Final submission-readiness review and author's final approval
- **Author-submitted prompt (abridged):**
  > "I have reviewed and approved Milestone 5. I accept the documented MVP limitations … Do not expand the implementation further. Perform one final submission-readiness review: 1 fresh-clone README check … 9 git diff --check … Record my final approval … Do not create a Git commit."

**Author decisions:**
- **Milestone 5 approved.**
- **Accepted MVP limitations:**
  - real Kafka broker delivery unverified;
  - single-dispatcher assumption;
  - head-of-line blocking;
  - `sessionStorage` token storage;
  - SQLite limitations;
  - no automated frontend tests.

**Claude Code review (actually run, documentation fixes only; no code, dependency or infrastructure changes):**
1. **Fresh-clone simulation:**
   - exported exactly the files that will be committed (`git ls-files -co --exclude-standard`, 128 files: 0 database files, 0 `node_modules`, 0 `bin`/`obj`) to a scratch folder;
   - `dotnet --version` 10.0.404; restore, build (0 warnings), **test 201/201**;
   - the API started with secrets from environment variables (the README's documented alternative; values generated for that run only), on port 5199 because the author's API holds 5186;
   - it created a **new** `claims.db` (16 users, 24 claims, 6 markets); health, Swagger and OpenAPI returned 200; the log showed "Outbox dispatch DISABLED";
   - `npm ci` and `ng build` succeeded (Angular CLI 22.3.0, project-local);
   - the author's database and user-secrets were not used.
2. **All 16 demo logins returned 200** on a fresh database.
   - The first attempt hit **429 after 10 logins**: that is the approved rate limit (D27) working as designed. The re-run raised `RateLimiting:Login:PermitLimit` via an environment variable for that run only.
   - The README now documents this behaviour.
3. **Documentation fixes:**
   - **Ordering overstated:** ARCHITECTURE §9 said the claimId key "keeps events for one claim in order", and §9.1 implied stronger ordering than implemented. Both now say **best effort**: same-action events share `occurredAt` and are ordered by random GUID; same-instant actions fall back to GUID order; consumers should use `fromStatus`/`toStatus` rather than arrival order. The README states the same, and that exactly-once and strict ordering are not claimed.
   - **Stale seed count:** §12 "about 30" claims corrected to 24 (D23).
   - **README:**
     - terminal 1 / terminal 2 labels;
     - all 16 demo emails written in full;
     - a list of every configuration value (required, committed non-secret, optional);
     - a 429 note;
     - a new "Assessment requirements coverage" table mapping each requirement to its implementation and documented limitations.
4. **Kafka is explicitly optional:** the default `Provider=None`, the README section, and the startup log all say so.
5. **Journal check:** the actual prompts are recorded as "Prompt (author, abridged)". The pre-journal prompts appear only in the entry titled "Retrospective addendum — prompts made before this journal existed", which is labelled as reconstructed and appended without altering earlier entries.
6. **Chubb and proprietary check:** the only occurrence of "Chubb" in tracked files is the journal quoting the author's design restriction ("no Chubb branding"). There are no Chubb logos, assets or information; the only image asset is the project's own "CP" `favicon.svg`.
7. **Hygiene:** nothing generated or sensitive is tracked or pending; `git diff --check` is clean.

- **Status:** **The author has approved the final state. The project is ready for the author's final commit and submission.** No commits were made by Claude Code.
> **Later update (editorial cross-reference, added at final review):** the author committed this state as `02d96bc`. This editorial review of the journal is a later, documentation-only change.
