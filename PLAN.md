# SecurePolicyHub: project plan

An insurance policy and claims platform in which every security claim is backed by an automated test that attempts the attack.

## 1. Decisions

| Area | Choice | Why |
|---|---|---|
| Repo | Monorepo: `/api`, `/web`, `/docs` | One PR can change an endpoint, its generated client and its screen. One CI pipeline, one link to share. |
| Runtime | .NET 10 (LTS), C# | The current LTS release. .NET 8 and 9 went out of support in November 2026. |
| API style | ASP.NET Core Web API with controllers | Still what most existing .NET codebases use. |
| Architecture | One deployable app, four projects: Domain, Application, Infrastructure, Api | Clear boundaries without the overhead of microservices. |
| Main database | PostgreSQL with EF Core | Runs natively on Apple Silicon and supports row-level security. |
| Second database | SQL Server, same EF model, separate migrations | Shows real SQL Server work, including a T-SQL stored procedure. |
| Frontend | Angular 22: standalone components, signals, reactive forms, Angular Material | Current Angular style. |
| Login | ASP.NET Core Identity + short-lived JWT + rotating refresh token | Identity handles password hashing, lockout and MFA. No hand-written cryptography. |
| API docs | Built-in OpenAPI document, Scalar UI | The Angular client is generated from the same document. |

Left out on purpose: microservices, Kubernetes, message brokers, MediatR and AutoMapper. This app does not need them, and recent MediatR and AutoMapper versions have commercial licensing. Handlers and mapping are plain C#.

### How the two databases are used

A `Database:Provider` setting selects PostgreSQL or SQL Server at startup. Each has its own migrations project. The integration tests run against both in CI.

PostgreSQL is the default for development. SQL Server is an optional Docker Compose profile, because its x64 container runs under emulation on ARM machines. GitHub Actions runs the SQL Server tests on x64.

## 2. What the application does

**Roles**

| Role | Can do |
|---|---|
| Customer | View own policies, submit and track own claims, upload documents |
| Agent | Create quotes and policies for assigned customers only |
| Claims adjuster | Review assigned claims, approve or reject up to a limit |
| Admin | Manage users and roles, read the audit log. Cannot approve claims. |

**Core rules**

- Policy: `Draft → Quoted → Active → Cancelled | Expired`
- Claim: `Submitted → UnderReview → Approved | Rejected → Paid`
- Invalid transitions are rejected in the domain layer, not only in the UI.
- A claim above a set amount needs a second approver, who cannot be the first one.
- A claim must fall within the policy's active dates and remaining coverage.
- Money is `decimal`, with explicit database precision.

## 3. Data model

| Table | Notes |
|---|---|
| `Users`, `Roles` | From ASP.NET Core Identity |
| `RefreshTokens` | Stores a hash only, plus family ID, expiry, revoked time |
| `Customers` | Linked to a user, assigned to an agent |
| `Policies` | Number, type, premium, coverage, status, dates, concurrency token |
| `Claims` | Policy, amount, status, assigned adjuster, concurrency token |
| `ClaimApprovals` | One row per decision, supports the two-person rule |
| `ClaimDocuments` | Metadata only; files live in storage under random names |
| `AuditEvents` | Append-only: who, what, which record, result, time, correlation ID |

Public IDs are GUIDs. They make guessing harder, but authorization is what protects the record.

Index foreign keys and the filtered or sorted columns (status, dates, owner). Page every list.

## 4. API

| Method and path | Access |
|---|---|
| `POST /api/v1/auth/register`, `/login`, `/refresh`, `/logout` | Public, strict rate limit |
| `POST /api/v1/auth/mfa/enable`, `/mfa/verify` | Signed-in user / login step two |
| `GET /api/v1/policies` | Results limited to what the caller may see |
| `GET /api/v1/policies/{id}` | Owner, assigned agent |
| `POST /api/v1/policies`, `PUT /api/v1/policies/{id}` | Assigned agent |
| `POST /api/v1/policies/{id}/activate`, `/cancel` | Assigned agent |
| `POST /api/v1/policies/{id}/claims` | Owner; requires an `Idempotency-Key` header |
| `GET /api/v1/claims`, `/claims/{id}` | Owner, assigned adjuster |
| `POST /api/v1/claims/{id}/approve`, `/reject` | Assigned adjuster within limit; second approver above it |
| `POST /api/v1/claims/{id}/documents` | Owner |
| `GET /api/v1/reports/claims-summary` | Admin |
| `GET /api/v1/admin/audit-events` | Admin |
| `PUT /api/v1/admin/users/{id}/role` | Admin, with a recent MFA check |

Conventions: Problem Details for all errors, `409` on concurrent edits, `404` rather than `403` for records the caller may not know exist, `429` with `Retry-After`, async with cancellation tokens throughout.

## 5. Security design

### Controls and the test that proves each one

API numbers refer to the OWASP API Security Top 10 (2023).

| Risk | Control | Test |
|---|---|---|
| Reading another user's record (API1, BOLA/IDOR) | Queries scoped to the caller, resource-based authorization handlers, PostgreSQL row-level security as a second layer | Customer A requests B's policy, claim and document: all `404` |
| Broken login (API2) | Lockout, TOTP MFA, short access tokens, refresh rotation with reuse detection | Replay a used refresh token: the whole token family is revoked |
| Forged JWT (API2) | Asymmetric signing; issuer, audience, expiry and algorithm all checked | `alg: none`, wrong key, wrong audience, expired: all `401` |
| Setting hidden fields (API3, mass assignment) | Separate request and response DTOs; entities never bound or returned | Send `status: Active` or `ownerId` when creating: rejected or ignored |
| Resource exhaustion (API4) | Rate limits per user and IP, body size limits, maximum page size | Burst returns `429`; `pageSize=100000` is rejected |
| Using another role's function (API5) | Deny by default through a fallback policy, plus named policies | Every endpoint × every role; the test fails if a new endpoint has no expectation |
| Abusing a business flow (API6) | Two-person approval, idempotency keys, concurrency tokens | Same adjuster approves twice; two simultaneous approvals; duplicate submission |
| SQL injection | EF Core LINQ, `FromSql` with parameters, allowlist for sort columns, least-privilege database user | Injection strings in every filter and sort parameter |
| Cross-site scripting | Angular escaping, no `bypassSecurityTrust*`, strict Content Security Policy | Stored script in a claim description renders as text |
| Cross-site request forgery | Bearer header for the API; `SameSite=Strict` cookie and an Origin check on refresh and logout | Refresh from a foreign Origin is refused |
| Malicious uploads | Size limit, type allowlist, file signature check, random names, no direct public URL | Renamed `.exe`, path traversal name, oversized file |
| Misconfiguration (API8) | Exact CORS origins, HSTS, security headers, no stack traces | Header checks; a forced error leaks nothing |
| Secrets and dependencies | User-secrets locally, secret store in the cloud, CodeQL, Dependabot, secret scanning | CI fails on high-severity findings |
| Missing evidence | Structured logs and audit events with no passwords, tokens or full personal data | Denied access creates an audit event; log output contains no token |

Server-side request forgery (API7) and unsafe use of third-party APIs (API10) do not apply, because the app makes no outbound calls from user input. The threat model says so.

### Details that are easy to get wrong

- **SQL injection.** `FromSql($"...{value}")` creates parameters. `FromSqlRaw` with a string built by hand does not. Column names can never be parameters, so sorting needs an allowlist.
- **Tokens in the browser.** The access token stays in memory. The refresh token is in an `HttpOnly`, `Secure` cookie. Nothing goes in `localStorage`.
- **CORS is not authorization.** It restricts browsers only. Every endpoint still checks the caller.
- **Angular guards are for usability.** The API enforces every rule again.
- **Row-level security.** The app must connect as a role that does not own the tables, otherwise PostgreSQL skips the policies. The user ID must be set each time a pooled connection is opened. A separate role runs migrations.
- **Audit log.** The app's database role gets `INSERT` and `SELECT` on that table, never `UPDATE` or `DELETE`.

## 6. Frontend

**Screens:** login with MFA, role-specific dashboard, policy list and detail, policy form, claim submission with upload, claim timeline, adjuster queue, audit log viewer.

**Structure:** `core/` (auth, interceptors, guards), `shared/` (UI components), `features/` (lazy-loaded policies, claims, admin).

- Typed API client generated from OpenAPI. CI fails if it is out of date.
- Signals for state. NgRx is not needed at this size.
- One interceptor attaches the token and performs a single shared refresh when several requests get `401` together.
- Server validation errors appear next to the matching form field.
- Every screen has loading, empty and error states.
- Keyboard use, labels and contrast are checked with axe.

## 7. Repository layout

```text
SecurePolicyHub/
  api/
    src/
      SecurePolicyHub.Domain/
      SecurePolicyHub.Application/
      SecurePolicyHub.Infrastructure/
      SecurePolicyHub.Migrations.Postgres/
      SecurePolicyHub.Migrations.SqlServer/
      SecurePolicyHub.Api/
    tests/
      SecurePolicyHub.UnitTests/
      SecurePolicyHub.IntegrationTests/
      SecurePolicyHub.SecurityTests/
  web/
  docs/
    threat-model.md
    security-controls.md
    adr/
  .github/workflows/
  docker-compose.yml
  README.md
```

## 8. Testing and CI

- **Unit:** state transitions, coverage rules, approval limits (xUnit).
- **Integration:** the real API against real databases using Testcontainers, never the EF in-memory provider, which does not behave like a relational database.
- **Security:** the attacks in section 5, named by risk.
- **Frontend:** Vitest for logic, plus a few Playwright journeys.
- **Pipeline:** API build and tests, web build and tests, SQL Server tests, CodeQL and a container scan run as parallel jobs. An OWASP ZAP baseline scan runs on a schedule.

## 9. Build order

Each phase ends with something that works and is tested.

1. **Foundation.** Solution, Angular app, Compose, health check, Problem Details, logging, CI. *Done when a clean clone starts by following the README and CI is green.*
2. **Login.** Identity, JWT, refresh rotation, lockout, rate limits, Angular login. *Done when the token attack tests pass.*
3. **Policies.** Model, endpoints, ownership checks, role matrix, screens. *Done when the BOLA, mass assignment and injection tests pass.*
4. **Claims.** Workflow, two-person approval, idempotency, concurrency, uploads. *Done when the race condition and upload tests pass.*
5. **Database depth.** Row-level security, database roles, audit log, SQL Server provider, T-SQL claims report, one query tuned with before and after plans. *Done when the tests pass on both databases.*
6. **Hardening.** MFA, CSP and headers, threat model, scanning, accessibility.
7. **Release.** Azure deployment with managed identity and Key Vault, demo accounts with fake data, README with diagram, short demo video. Check Azure pricing before creating anything.

Phases 1 to 3 are the smallest version worth showing. If time runs short, cut from the end of the list.

## 10. Improvements that make it stand out

In priority order:

1. **Attack test suite.** Most portfolio projects list security features. This one lets a reviewer run the attacks.
2. **Security controls page.** `docs/security-controls.md` links each risk to its code and its test.
3. **Row-level security demo.** Remove the application check in a test and show that the database still blocks the read.
4. **Two-person claim approval.** A realistic insurance rule that covers authorization, concurrency and auditing together.
5. **Broken-then-fixed notes.** Short write-ups showing a vulnerable snippet, the exploit and the fix. Keep them in docs, never in the deployed app.
6. **Later options.** Passkey login, Microsoft Entra ID sign-in, OpenTelemetry traces, a tamper-evident audit log.

## 11. Tools used

- .NET 10 SDK
- Node 24.15 or later (the Angular 22 CLI needs 22.22.3+, 24.15+ or 26+)
- Docker, with PostgreSQL and SQL Server run as containers
- A dev container, so the project can run in GitHub Codespaces with nothing installed locally
