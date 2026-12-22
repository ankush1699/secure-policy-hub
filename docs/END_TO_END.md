# End to end

How the system works today, phase by phase. Only finished work is described.

## Servers and ports

| Container | Runs | Port | Reachable from |
|---|---|---|---|
| `web` | nginx with the built Angular files | 8081 → 8080 | Your machine only (`127.0.0.1`) |
| `api` | ASP.NET Core | 8080 | The Docker network |
| `postgres` | PostgreSQL 18 | 5432 | The Docker network |

Compose starts them in order: PostgreSQL must be healthy before the API starts, and `web` counts as healthy only when it can reach the API.

## Phase 1: foundation

**Built:** the API skeleton, the Angular shell with a status page, PostgreSQL, containers, CI and Codespaces setup.

### From screen to database and back

1. The browser opens `/`. nginx sends `index.html` and puts a new random nonce in the page and in the Content Security Policy header.
2. Angular's router (`web/src/app/app.routes.ts`) loads the status page only when it is needed.
3. `status-page.ts` calls `GET /api/v1/system/status` with `httpResource`, which exposes loading, error and value as signals.
4. nginx (`web/nginx.conf`) forwards `/api` to the API and passes on the client's address.
5. The request goes through the middleware in `Program.cs`: forwarded address, correlation ID, security headers, error handling, CORS.
6. `SystemController` asks `IDatabaseProbe`. The implementation, `DatabaseProbe`, uses EF Core to open a PostgreSQL connection.
7. The answer returns as JSON. If anything throws, the caller gets a generic error with a correlation ID, and the details go to the log only.

### Database

One database, `policyhub`. No tables yet. The connection string comes from an environment variable, and its password is random for each installation.

### Security decisions

| Threat | Options | Choice | Code | Test |
|---|---|---|---|---|
| Errors expose stack traces or connection strings | Return the exception; return a generic error | Generic error plus a correlation ID to find it in the log | `Program.cs` | `An_unexpected_error_reveals_nothing_about_the_code` |
| A malicious site reads API data | Allow all origins; allow exact ones | Exact origins; empty by default | `Program.cs` | `Other_origins_get_no_cors_permission` |
| Injected script runs in the page | No policy; allow inline code; nonce | A nonce that changes on every page load | `web/nginx.conf` | CI job "Clean clone starts with Docker Compose" checks the header and nonce |
| Attacker writes fake log lines | Trust the caller's ID; ignore it; validate it | Accept only 8 to 64 letters, digits and hyphens | `CorrelationIdMiddleware.cs` | `A_suspicious_correlation_id_is_replaced` |
| Direct access to API or database | Publish all ports; publish one | Publish only the web port, on localhost | `docker-compose.yml` | None |

Tests are in `api/tests/SecurePolicyHub.SecurityTests/MisconfigurationTests.cs`.

### Try it

```bash
./scripts/init-env.sh
docker compose up --build --wait
curl -i http://localhost:8081/api/v1/system/status
```

Look for the security headers and `X-Correlation-ID`. Then run `docker compose stop postgres` and press **Check again** on the page: the database shows as unavailable while the API keeps answering.
