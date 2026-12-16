# AGENTS.md — VinDining Project Guide & Agent Rules

Single source of truth for all coding agents (Antigravity, Claude Code, Codex) working in this repository. Load this file once at session start instead of rescanning unrelated folders.

## 1. Project Overview & Directory Map

**VinDining** is a Fine Dining Restaurant Management System (**Chuyên đề Tổng Hợp — CDTH**) covering online multi-table reservations with VNPAY / VietQR deposit, real-time floor plan and check-in, view-only QR E-Menu with service calls, Waitstaff Mobile POS with Course Firing, hands-free Kitchen KDS, Expediter Pass QA/Remake, Cashier 80mm billing with deposit deduction, and Manager operations/reports.

| Area | Stack | Path |
| :--- | :--- | :--- |
| **Backend API** | ASP.NET Core (.NET 9, MVC + RESTful API), EF Core 9, SQL Server, ASP.NET Core Identity + JWT Bearer, DB-backed dynamic RBAC (24 permissions), SignalR (`TableHub`, `KitchenHub`), VNPAY + VietQR EMVCo | `backend/src/API/` |
| **Backend Tests** | xUnit, Moq, EF Core InMemory, `WebApplicationFactory` (20 test files, 150 tests) | `backend/tests/UnitTests/` |
| **Frontend Web** | React 19, TypeScript, Vite 8, Tailwind CSS v4, TanStack Query v5, Zustand v5, `@microsoft/signalr`, Vitest (4 files, 47 tests), Playwright E2E (9 specs) | `frontend/` |
| **Mobile App** | Capacitor Android Hybrid wrapper reading `../frontend/dist` | `mobile/` |
| **API / Load Tests** | Postman Collection / Newman (7 modules, 28 requests) + k6 load script (30 VUs) | `tests/api/` |
| **CI/CD & Docker** | GitHub Actions (`ci-cd.yml`, `rbac-migration.yml`), Dockerfiles, `docker-compose.yml`, GHCR images | `.github/workflows/`, `docker-compose.yml` |

### Reference Docs (Load On Demand)
- `CONTEXT.md` — Canonical domain glossary (Ubiquitous Language) and entity relationships.
- `docs/Diagram/BAO_CAO_PHAN_TICH_HE_THONG.md` — Primary functional analysis (actors, 21 use cases, business rules).
- `docs/prototype/PROTOTYPE_RULES.md` — Figma MCP direct-prototype rules, screen inventory, visual tokens, sample data, and banned-feature list.
- `docs/rbac-permissions.md` — Exact 24-permission × 4-role RBAC matrix and enforcement rules.
- `docs/reservation-business-analysis.md` — Multi-table reservation rules, 17-minute hold, and deadlock-free locking.
- `docs/TEST_CASES.md` — Human-authored test cases mapped to automated suites (**update first before writing tests**).
- `docs/CAU_TRUC_DU_AN.md` — File-by-file module inventory.
- `docs/ci-cd-guide.md` — GitHub Actions CI/CD, GHCR publishing, and `main` branch protection guide.

## 2. Core Engineering & AI Workflow Rules

### Source of Truth & Scope Discipline
- **Priority order**: `docs/Diagram/BAO_CAO_PHAN_TICH_HE_THONG.md` > `docs/adr/0004-retire-table-display-and-adopt-leather-folder-cashier-printing.md` > `docs/rbac-permissions.md` & `docs/reservation-business-analysis.md` > `CONTEXT.md` > `docs/prototype/PROTOTYPE_RULES.md`. Trust live source code for implemented behavior; flag doc-vs-code drift explicitly.
- **Documented scope only**: Implement only features, roles, fields, and statuses present in the source-of-truth docs. Log ambiguities in `docs/prototype/OPEN_QUESTIONS.md`.
- **Excluded items (never add)**: drinks bar / bartender; allergy tags, allergen fields, or allergy alerts; fixed `TableDisplay` screens; guest self-ordering from QR E-Menu; kitchen paper printers; guest accounts/login. Full list: `docs/prototype/PROTOTYPE_RULES.md` §3.

### Token-Efficient AI Delivery Workflow
1. **Context-first**: Read `AGENTS.md`, `CONTEXT.md`, and the single relevant spec doc before editing code instead of re-reading unrelated folders every turn.
2. **Direct Prototype via Figma MCP -> Code**: Design and iterate clickable prototypes directly in Figma (via local Figma MCP) without blocking on separate manual wireframes; edit visual layers directly in Figma when faster than prompt re-generation, then implement UI from the approved prototype.
3. **Test-Case-First**: Write or update concrete test cases (ID, scenario, input/precondition, expected outcome, edge cases) in `docs/TEST_CASES.md` **before** generating or modifying automated unit/integration tests.

### Engineering Standards
- **SOLID & MVC Boundaries**: Keep Controllers thin (HTTP routing, DTO binding, policy attributes, status codes), Services responsible for business rules and transactions, Models/DTOs focused on contracts, and React components decoupled from raw API shapes via `frontend/src/services/api/` and `frontend/src/domain/`.
- **Concurrency & Failure Modes**: Acquire `ITableConcurrencyLock` in ascending `TableId` order for multi-table mutations; cover edge cases, timeouts, and RBAC denial paths (`401`/`403`) alongside happy paths.
- **Reproduce First**: Reproduce bugs and isolate root causes before applying fixes.
- **Secrets Hygiene**: Keep credentials, JWT secrets, payment keys, and DB connection strings in `.env` (gitignored); keep `.env.example` updated with placeholders.
- **Clean Output Style**: Keep explanations concise and direct. Omit internal spec codes (`BR-01`, `UC-xx`) from user-facing UI copy and casual summaries unless requested.

## 3. Domain Invariants

Full glossary in `CONTEXT.md`. Key non-negotiables:
- **Roles (exact 4)**: `Admin` (displayed as `Manager` in UI profile), `Waitstaff`, `Expediter`, `Cashier`. Guests have zero accounts and prove reservation ownership via `BookingCode` + phone number.
- **Table statuses (exact 6)**: `Available`, `LockedForPayment`, `Reserved`, `Occupied`, `PaymentPending`, `Cleaning`.
- **Reservations & deposits**: 1–4 tables in the same zone (`MainHall`, `VIP`, `Balcony`), 1–20 guests, 120-minute default slot, **17-minute payment hold** (15 + 2 grace). Deposit = `30% × Set Menu × guests` or `500.000 ₫ × guests` (VNPAY / VietQR). Free cancellation `>= 4h` before reservation time; `< 4h` forfeits deposit (Admin approves force-majeure exceptions). `NoShow` is manual after 15-minute grace.
- **Orders, KDS & Pass**: Waitstaff-only ordering (or auto-created on Set Menu check-in); Course 1 + drinks fire immediately (`Preparing`), later courses stay `Hold` until `CourseFiring`; KDS (`/kds`) is anonymous, hands-free, view-only; only `Expediter`/`Admin` confirms `Served` or triggers `Remake`.
- **Invoices**: `ServiceCharge = 5%`, `VAT = 10%` on `(Subtotal + ServiceCharge)`, `AmountDue = MAX(0, TotalAmount - Deposit)` (minimum-spend rule, no cash refund of excess deposit). Checkout transitions table to `Cleaning`; staff mark `Available` after reset.

## 4. Essential Commands & CI/CD

```bash
# Backend build & tests (150 xUnit + integration tests, no SQL Server required)
dotnet build backend/Restaurant.sln --nologo
dotnet test backend/Restaurant.sln --nologo -v minimal
dotnet test backend/Restaurant.sln --collect:"XPlat Code Coverage" --results-directory backend/TestResults

# Frontend install, lint, typecheck, unit tests (47 Vitest tests), build, E2E
npm --prefix frontend ci
npm --prefix frontend run lint
npm --prefix frontend exec tsc -- -b
npm --prefix frontend run test
npm --prefix frontend run build
npm --prefix frontend run e2e

# Local full stack via Docker Compose (SQL Server :1433, API :5159, Web :3000)
cp .env.example .env && docker compose up -d --build

# API regression (Newman) & load test (k6) against live API (:5159)
npx newman run tests/api/postman/VinDining.postman_collection.json -e tests/api/postman/VinDining.local.postman_environment.json
k6 run tests/api/k6/load-test.js
```

- **CI/CD (`.github/workflows/ci-cd.yml`)**: Runs Backend CI + Frontend CI on push/PR to `main`, publishes Docker images to GHCR (`ghcr.io/andrewqng/vindining-backend`, `ghcr.io/andrewqng/vindining-frontend`), and deploys automatically via SSH (`cd-deploy` + `docker-compose.prod.yml`) to `/opt/vindining` on the VPS (`http://103.75.185.94:3000`).
- **RBAC SQL Server check (`.github/workflows/rbac-migration.yml`)**: Runs on PRs touching `backend/src/API/Data/**` via Windows LocalDB (2 startups, 24 permissions / 48 grants).
- **Demo accounts** (password `VinDining@2026`): `long.dh` (Admin), `mai.tt` (Waitstaff), `quan.lm` (Expediter), `ha.pt` (Cashier).

## 5. Workspace Skills (`.agents/skills/`)

Load the matching `SKILL.md` before executing local work in that domain:

| Skill | Path | Trigger When |
| :--- | :--- | :--- |
| `prd-development` | `.agents/skills/prd-development/SKILL.md` | Drafting or refining PRD / BRS / SRS documents |
| `user-story-mapping` | `.agents/skills/user-story-mapping/SKILL.md` | Mapping end-to-end role journeys and release slices |
| `user-story` | `.agents/skills/user-story/SKILL.md` | Writing Mike Cohn user stories with Gherkin acceptance criteria |
| `planning-with-files` | `.agents/skills/planning-with-files/SKILL.md` | Tracking multi-step work (>5 actions) across disk planning files |
| `clean-architecture` | `.agents/skills/clean-architecture/SKILL.md` | Structuring backend MVC Controllers, Services, and REST boundaries |
| `dotnet-backend-patterns` | `.agents/skills/dotnet-backend-patterns/SKILL.md` | Writing or optimizing C#/.NET 9, EF Core 9, DI, and integration tests |
| `architecture-decision-records` | `.agents/skills/architecture-decision-records/SKILL.md` | Recording or revising architectural trade-offs in `docs/adr/` |
| `openapi-spec-generation` | `.agents/skills/openapi-spec-generation/SKILL.md` | Designing or verifying OpenAPI 3.1 contracts and DTO schemas |
| `database-schema-designer` | `.agents/skills/database-schema-designer/SKILL.md` | Designing SQL Server tables, 3NF relations, indexes, or EF migrations |
| `drawio-skill` | `.agents/skills/drawio-skill/SKILL.md` | Generating or exporting `.drawio` diagrams (UML, ERD, architecture) |
| `zoom-out` | `.agents/skills/zoom-out/SKILL.md` | Stepping back to audit system-level alignment and scope drift |
