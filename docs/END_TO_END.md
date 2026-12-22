# End to end

How the system works today, phase by phase. Only finished work is described.

## Servers and ports

| Container | Runs | Port | Reachable from |
|---|---|---|---|
| `web` | nginx with the built Angular files | 8081 → 8080 | Your machine only (`127.0.0.1`) |
| `api` | ASP.NET Core | 8080 | The Docker network |
| `migrate` | A program that updates the schema, then exits | None | Nowhere |
| `postgres` | PostgreSQL 18 | 5432 | The Docker network |

Compose starts them in order: PostgreSQL must be healthy, then `migrate` must succeed, then the API starts, and `web` counts as healthy only when it can reach the API.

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

## Phase 2: login

**Built:** registration, sign-in, sign-out, token renewal, lockout, rate limits, roles, an administration screen for users, a separate migration step, and browser tests.

### From screen to database and back: signing in

1. `web/src/app/features/auth/login-page.ts` sends the form through `AuthService.login` in `core/auth/auth.service.ts`.
2. `Program.cs` middleware counts the request. More than 10 password attempts a minute from one address get `429`.
3. `AuthController.SignIn` checks the shape of the input and calls `IAuthService`, implemented by `Infrastructure/Identity/AuthService.cs`.
4. `ReserveAttemptAsync` adds one to the failure count in a single `UPDATE` that matches no row if the account is locked.
5. The password is checked against the stored hash. For an unknown email a dummy hash is checked, so both take the same time.
6. On success the count is cleared, a `Session` row and a `RefreshToken` row are written, and `AccessTokenIssuer` signs a JWT with the user ID, role and session ID.
7. The browser gets the access token in the body and the refresh token in a cookie. Angular keeps the first in memory. It cannot see the second.

### After that

- **Every call:** `auth.interceptor.ts` adds the token. The API checks the signature in memory, without a database query, then the endpoint's policy from `AccessPolicies.cs`.
- **After 10 minutes:** a call gets `401`. The interceptor asks for one refresh, shared by all waiting calls, and repeats them. Browser tabs take turns with a Web Lock, because they share one cookie.
- **After a page reload:** the token in memory is gone. `app.config.ts` refreshes before the first screen appears.

### Database

| Table | Contents |
|---|---|
| `Users` | Email, name, password hash, failure count, lock time |
| `Roles`, `UserRoles` | Four fixed roles. A unique index allows one role per user. |
| `Sessions` | One row per sign-in: user, expiry (7 days), time revoked |
| `RefreshTokens` | SHA-256 hash, session, time used |
| `UserClaims`, `UserLogins`, `UserTokens`, `RoleClaims` | Created by Identity, not used yet, closed to the API |

Two database roles: `policyhub_owner` creates tables, `policyhub_app` reads and writes only what each migration grants. The first administrator comes from `.env` through the `migrate` container, because registration only creates customers.

### Security decisions

| Threat | Options | Choice | Code | Test |
|---|---|---|---|---|
| Script steals the session | `localStorage`; cookie for everything; memory plus cookie | Access token in memory, refresh token in an `HttpOnly` cookie | `auth.service.ts`, `RefreshCookie.cs` | `login.spec.ts` |
| Stolen refresh token | Long-lived token; rotation; rotation with reuse detection | Rotation with reuse detection. The second use ends the session. | `AuthService.RefreshAsync` | `Replaying_a_used_refresh_token_ends_the_whole_session` |
| Two refreshes at the same instant | Check, then update; one conditional `UPDATE` | One conditional `UPDATE`. The database picks a single winner. | `AuthService.RefreshAsync` | `Parallel_use_of_one_refresh_token_succeeds_at_most_once_and_leaves_no_live_token` |
| Forged token | Shared secret (HS256); key pair (ES256) | Key pair, with algorithm and token type fixed | `JwtBearerSetup.cs` | `ForgedTokenTests` |
| Parallel password guesses beat the lockout | Count failures afterwards; count attempts first | Count first, clear on success | `AuthService.ReserveAttemptAsync` | `Parallel_guesses_cannot_get_past_the_lockout` |
| Login reveals who has an account | Helpful messages; one message | One message and equal hashing work | `AuthService.SignInAsync` | `An_unknown_user_a_wrong_password_and_a_locked_account_look_the_same` |
| Another site triggers a refresh | `SameSite` alone; CSRF token; `SameSite` plus `Origin` | `SameSite=Strict` plus an exact `Origin` | `RequireTrustedOriginAttribute.cs` | `Another_website_cannot_use_the_refresh_cookie` |
| New endpoint left open by mistake | Open by default; signed-in by default; closed by default | Closed to everybody until it names a policy | `AccessPolicies.cs` | `RoleMatrixTests` |
| Someone registers as administrator | Role field; customers only | Customers only. Unknown fields are refused. | `AuthController.cs`, `Program.cs` | `Registration_cannot_choose_a_role` |
| The API's database login is abused | One database user; two | Two, and explicit grants | `postgres-roles.sh`, `Login` migration | `DatabaseRoleTests` |

**The `Secure` cookie on `http://localhost`.** Browsers send `Secure` cookies over HTTPS only, but Chrome, Edge and Firefox treat `localhost` as safe. The browser test in CI proves this for Chromium. Safari does not make the exception, so use another browser locally. Any real deployment must use HTTPS.

What is deliberately not solved is listed under "Known limits" in [security-controls.md](security-controls.md).

### Try it

Create an account at <http://localhost:8081>. In the browser's developer tools:

- **Application → Cookies** shows `__Secure-refresh` marked `HttpOnly`. `document.cookie` in the console is empty.
- **Network**, then reload the page: one call to `/auth/refresh` restores the session.

Then sign in as the administrator (`grep FIRST_ADMIN .env`) and change the new user's role. The attacks run with:

```bash
dotnet test api/tests/SecurePolicyHub.SecurityTests
```

## Phase 3: policies

**Built:** customers and their agents, policies with a life cycle, a searchable list, screens for agents, customers and administrators.

| Role | Can |
|---|---|
| Customer | See their own policies, once they are quoted |
| Agent | Create, edit, quote, activate and cancel policies of the customers assigned to them |
| Admin | Assign agents to customers. Cannot open policies. |
| Adjuster | Nothing yet |

A policy moves `Draft → Quoted → Active → Cancelled`. An active policy counts as `Expired` after its end date. That is calculated when it is read, so no nightly job can fail to run.

### From screen to database and back: an agent edits a draft

1. `web/src/app/features/policies/policy-form-page.ts` loads the policy and remembers its `version`.
2. On save it sends the terms and that version with `PUT /api/v1/policies/{id}`.
3. `PoliciesController.Change` allows agents only. Other roles get `403`.
4. `PolicyService.FindAsync` looks for the policy among those of the agent's customers. If it is not there, the answer is `404`.
5. `PolicyAccessHandler` compares the caller with the agent on the loaded record. It would still refuse if the query were wrong.
6. `Policy.Change` in the domain layer checks that the policy is a draft and that the terms make sense. A broken rule becomes `422` with a sentence for the user.
7. The `UPDATE` includes `WHERE "Version" = ...`. If someone saved in between, no row matches and the answer is `409`.
8. The screen shows the saved policy, or the message next to the form.

### Database

| Table | Contents |
|---|---|
| `Customers` | One row per customer: their user, and the agent who looks after them |
| `Policies` | Number, type, status, premium, coverage, dates, version |

Money is `numeric(18,2)`, so there are no rounding surprises. Policy numbers are random, because counting numbers would tell anyone how many policies exist. The migration also created `Customers` rows for people who had registered before.

### Security decisions

| Threat | Options | Choice | Code | Test |
|---|---|---|---|---|
| Opening another customer's policy by changing the ID | Trust that GUIDs are hard to guess; check after loading; limit the query | Limit the query and check after loading | `PolicyService.VisibleTo`, `PolicyAccess.cs` | `BrokenObjectLevelAuthorizationTests` |
| Finding out which IDs exist | `403` for others' records; `404` for both | `404` for both | `PoliciesController.FindAsync` | `A_customer_cannot_find_out_that_someone_elses_policy_exists` |
| Sending `status: Active` when creating | Bind the entity; ignore extra fields; refuse them | Separate request type, extra fields refused | `CreatePolicyRequest`, `Program.cs` | `MassAssignmentTests` |
| SQL injection through sorting | Put the column name in the SQL; check it against a list; use an enum | Enum | `PolicySort`, `PolicyService.Sorted` | `InjectionTests` |
| Lost update | Last one wins; lock while editing; version number | Version number | `Policy.Version` | `Of_many_simultaneous_edits_exactly_one_wins` |
| An agent approves their own insurance | Trust; rule | An agent cannot be assigned to themselves | `Customer.AssignTo` | `A_customer_who_became_an_agent_cannot_manage_their_own_policies` |
| Two administrators remove each other at the same moment | Count first, then change; serializable transaction | Serializable transaction. One of them gets `409`. | `UserAdministration.ChangeRoleAsync` | `Admins_who_demote_each_other_in_parallel_leave_one_admin` |

### Try it

1. Register two people. Sign in as the administrator, give one the role Agent, then assign the other to them under **Customers**.
2. Sign in as the agent, create a policy and send the quote.
3. Sign in as the customer in a private window and open the policy. Copy its address.
4. Register a third person and paste the address: "This record does not exist, or you do not have access to it."
