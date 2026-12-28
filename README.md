# SecurePolicyHub

An insurance policy and claims platform: an ASP.NET Core API in C#, an Angular app, and PostgreSQL or SQL Server. The security controls are backed by automated tests that attempt the attack, and CI runs them on every pull request.

## What it does

Customers file claims on their policies and upload documents. Agents create policies for the customers assigned to them. Adjusters decide claims, and a claim above 10,000 needs two different adjusters. Administrators manage roles and read the audit log, but cannot approve claims.

## Security

- Access tokens last 10 minutes. Refresh tokens work once, and using one twice ends the session.
- Two-step sign-in with an authenticator app, required for administrators.
- Policies and claims are checked against the caller twice: in the query and again after loading. On PostgreSQL, row-level security checks a third time.
- Parallel claims cannot exceed a policy's coverage, and a repeated submission creates one claim.
- The API's database role cannot change tables or edit the audit log.

The attack tests cover access to other users' records, SQL injection, forged tokens, token reuse, mass assignment, disguised uploads and race conditions. There are 146 of them on PostgreSQL and 126 on SQL Server. [Security controls](docs/security-controls.md) links each risk to its code and, where there is one, its test. It also lists the known limits.

## Built with

| Part | Technology |
|---|---|
| API | .NET 10, ASP.NET Core, Entity Framework Core, ASP.NET Core Identity |
| Web | Angular 22, TypeScript, Angular Material, nginx |
| Data | PostgreSQL 18, SQL Server 2022 with a T-SQL stored procedure |
| Tests | xUnit, Testcontainers, Vitest, Playwright |
| Delivery | Docker Compose, GitHub Actions, Grype and OWASP ZAP scans |

Bicep files for Azure Container Apps are included, but the app has not been deployed.

## Run it

You need Docker, or nothing at all if you use GitHub Codespaces (**Code → Codespaces → Create codespace**).

```bash
./scripts/init-env.sh
docker compose up --build --wait
```

Open <http://localhost:8081> in Chrome, Edge or Firefox and create an account. Safari refuses secure cookies on plain `http://localhost`, so signing in there does not survive a page reload.

To sign in as the administrator, look up the generated password:

```bash
grep FIRST_ADMIN .env
```

Administrators need two-step sign-in: the app asks you to scan a QR code with an authenticator app first.

Stop with `docker compose down`. Add `-v` to delete the data as well.

To start with example people, policies and claims, add the demo file. The accounts are listed in [the demo script](docs/demo-video.md).

```bash
docker compose -f docker-compose.yml -f docker-compose.demo.yml up --build --wait
```

To run on SQL Server instead, see [End to end, phase 5](docs/END_TO_END.md#phase-5-database-depth).

## Develop

Requires the .NET 10 SDK and Node 24. Codespaces has both.

| Task | Command |
|---|---|
| Build the API | `dotnet build api/SecurePolicyHub.slnx` |
| Run all API tests (needs Docker) | `dotnet test api/SecurePolicyHub.slnx` |
| Run only the attack tests | `dotnet test api/tests/SecurePolicyHub.SecurityTests` |
| Run them on SQL Server | `TEST_DATABASE=SqlServer dotnet test api/tests/SecurePolicyHub.SecurityTests --filter Database!=Postgres` |
| Install web packages | `npm --prefix web ci` |
| Lint, test, build the web app | `npm --prefix web run lint`, `npm --prefix web test`, `npm --prefix web run build` |
| Browser tests against the running Compose stack | `npm --prefix web run e2e`. Start the stack with `CREDENTIAL_ATTEMPTS_PER_MINUTE=1000` first, because the tests sign in often. |
| Add a migration after changing the model | see [Architecture](docs/architecture.md#database-changes) |
| Regenerate the Angular API types | build the API, then `npm --prefix web run generate:api` |

## Documentation

| Document | Contents |
|---|---|
| [End to end](docs/END_TO_END.md) | How each phase works, from screen to database, with the security decisions |
| [Architecture](docs/architecture.md) | Diagrams of the containers, layers and request path |
| [Security controls](docs/security-controls.md) | Each risk, the code that stops it and the test that attacks it |
| [Threat model](docs/threat-model.md) | What could go wrong, what is done about it, what is left |
| [Walkthrough](docs/walkthrough.md) | Reading order, Spring Boot comparisons, questions about the design |
| [Query tuning](docs/query-tuning.md) | One slow query, with plans before and after |
| [Deployment](docs/deployment.md) | How to run it in Azure, with cost and limits. Not deployed yet. |
| [Demo video script](docs/demo-video.md) | Four minutes, step by step |
| [Plan](PLAN.md) | The design as written before the first line of code |
| [Decisions](docs/adr/) | One record per major decision |
