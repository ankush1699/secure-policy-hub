# End to end

How the system works today, phase by phase. Only finished work is described.

## Servers and ports

| Container | Runs | Port | Reachable from |
|---|---|---|---|
| `web` | nginx with the built Angular files | 8081 → 8080 | Your machine only (`127.0.0.1`) |
| `api` | ASP.NET Core | 8080 | The Docker network |
| `migrate` | A program that updates the schema, then exits | None | Nowhere |
| `postgres` | PostgreSQL 18 | 5432 | The Docker network |
| `sqlserver` | SQL Server 2022, only with `docker-compose.sqlserver.yml` | 1433 | The Docker network |

Compose starts them in order: PostgreSQL must be healthy, then `migrate` must succeed, then the API starts, and `web` counts as healthy only when it can reach the API.

## Phase 1: foundation

**Built:** the API skeleton, the Angular shell with a status page, PostgreSQL, containers, CI and Codespaces setup.

### From screen to database and back

1. The browser opens `/`. nginx sends `index.html` and puts a new random nonce in the page and in the Content Security Policy header.
2. Angular's router (`web/src/app/app.routes.ts`) loads the status page only when it is needed.
3. `status-page.ts` calls `GET /api/v1/system/status` with `httpResource`, which exposes loading, error and value as signals.
4. nginx (`web/nginx.conf.template`) forwards `/api` to the API and passes on the client's address.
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
| Injected script runs in the page | No policy; allow inline code; nonce | A nonce that changes on every page load | `web/nginx.conf.template` | CI job "Clean clone starts with Docker Compose" checks the header and nonce |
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
| Parallel password guesses beat the lockout | Count failures afterwards; count attempts first | Count first, clear on success | `PasswordCheck.ReserveAttemptAsync` | `Parallel_guesses_cannot_get_past_the_lockout` |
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

Then sign in as the administrator (`grep FIRST_ADMIN .env`), set up two-step sign-in as the page asks, and change the new user's role. The attacks run with:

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
| Adjuster | Nothing here. Their work is in phase 4. |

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

## Phase 4: claims

**Built:** filing claims, review and approval by adjusters, documents, and protection against requests that arrive at the same moment.

| Role | Can |
|---|---|
| Customer | File a claim on their own policy, follow it, add documents until it is decided |
| Adjuster | See new claims, take one over, approve, reject, record the payment |
| Agent, Admin | Nothing |

A claim moves `Submitted → UnderReview → Approved → Paid`, or from `UnderReview` to `Rejected`. The adjuster who takes a claim decides first. Above $10,000 a second adjuster has to approve too.

An adjuster sees new claims, claims they worked on, and claims that wait for a second approval. They never see a claim they filed themselves as a customer.

### From screen to database and back: filing a claim

1. `web/src/app/features/claims/claim-form-page.ts` creates one random key when the form opens. It sends the key as the `Idempotency-Key` header with every attempt.
2. `ClaimsController.Submit` allows customers only and checks the shape of the input.
3. `ClaimService.SubmitAsync` looks for the policy among the customer's own. If it is not there, the answer is `404`.
4. If this customer already used the key, the stored fingerprint of the first request decides. Same content: they get the first claim back. Other content: `422`.
5. `Claim.Submit` in the domain layer checks amount and date.
6. In one transaction, the claim is inserted and the policy's `ClaimedAmount` is raised. The `UPDATE` matches only if the policy is active, the date fits and enough coverage is left. If no row matches, everything is undone and the customer reads why.
7. The screen opens the new claim.

### A large claim, step by step

1. The first adjuster presses **Start review**. `ClaimsController.Review` loads the claim, `ClaimAccessHandler` checks it again, and `Claim.StartReview` moves it on.
2. They press **Approve**. `Claim.Approve` records who approved. The amount is above the limit, so the status stays `UnderReview`.
3. The API answers with the list of actions this person can still take. It is empty now, so `claim-detail-page.ts` shows no buttons.
4. A second adjuster finds the claim in their list and approves or rejects it.
5. After the last approval, the first adjuster records the payment. The money itself moves outside this system.

### Documents

The upload goes to `ClaimsController.AddDocument`. `DocumentCheck.cs` reads the first bytes and accepts only PDF, PNG and JPEG with a matching file name. `FileDocumentStore.cs` writes the file under a random name into the `documents` volume, which nginx does not serve. The database keeps the original name for display. Downloads pass the same ownership checks as the claim.

### Database

| Table | Contents |
|---|---|
| `Claims` | Number, policy, customer, amount, status, adjuster, idempotency key, fingerprint of the request, version |
| `ClaimApprovals` | One row per decision: who, what, when, reason. One per adjuster and claim. |
| `ClaimDocuments` | Display name, detected type, size, random storage name |
| `Policies.ClaimedAmount` | New column: the total of all claims that were not rejected |

The API's database role can insert decisions and document records but not change or delete them.

### Security decisions

| Threat | Options | Choice | Code | Test |
|---|---|---|---|---|
| One dishonest adjuster approves a large claim | Trust; report afterwards; two people | Two people, checked in the domain and by a unique index | `Claim.Approve`, `ClaimTables.cs` | `One_adjuster_cannot_approve_a_large_claim_alone`, `Parallel_approvals_by_one_adjuster_count_once` |
| An adjuster decides their own claim | Trust; hide it | Hidden by the query, refused by the handler | `ClaimService.VisibleTo`, `ClaimAccess.cs` | `An_adjuster_cannot_handle_a_claim_from_their_own_time_as_a_customer` |
| Parallel claims exceed the coverage | Add up, then insert; lock the policy; one conditional `UPDATE` | One conditional `UPDATE`, plus a `CHECK` in the table | `ClaimService.ReserveCoverageAsync` | `Parallel_claims_cannot_exceed_the_coverage` |
| A lost answer or a double click files a claim twice | Disable the button; idempotency key | A key per customer with a unique index | `ClaimService.SubmitAsync` | `Sending_one_claim_many_times_in_parallel_creates_it_once` |
| A key is reused with other content | Ignore the difference; refuse | Refuse, by comparing fingerprints | `ClaimService.FindEarlierAsync` | `A_key_cannot_be_reused_for_another_claim` |
| A program is uploaded as `invoice.pdf` | Trust the name; trust the content type; read the content | Read the first bytes and compare with the name | `DocumentCheck.cs` | `A_disguised_file_is_refused_and_not_stored` |
| The file name leads outside the directory | Clean the name; do not use it | The name is never used as a path | `FileDocumentStore.cs` | `A_path_in_the_name_does_not_leave_the_directory` |
| An uploaded file runs as a page on our address | Show it in the browser; download only | Download only, with the type we detected | `ClaimsController.GetDocument` | `A_document_can_be_uploaded_and_downloaded_unchanged` |
| A script hidden in the description runs for the adjuster | Clean the text; show it as text | Angular shows it as text, and the Content Security Policy blocks inline code | `claim-detail-page.ts`, `nginx.conf.template` | `claims.spec.ts` |

### Try it

1. Register four people. As the administrator, make one an Agent and two Adjusters, and assign the agent to the fourth.
2. As the agent, create a policy with a coverage of 50,000, send the quote and activate it.
3. As the customer, open the policy and file a claim of 20,000. Upload a PDF. Then rename a text file to `.pdf` and try that one.
4. As the first adjuster, start the review and approve. The buttons disappear.
5. As the second adjuster, approve. The first one can now mark the claim as paid.

Or run the whole journey in a browser: `cd web && npx playwright test claims`.

## Phase 5: database depth

**Built:** row-level security in PostgreSQL, an append-only audit log with a screen for administrators, a second database (SQL Server) with its own migrations and a stored procedure, a claims report, and one measured query improvement.

### From screen to database and back: a customer asks for someone else's policy

1. The request reaches `PoliciesController.Get` with a valid token of the wrong customer.
2. EF Core opens a connection. `RowSecurityInterceptor.cs` first sends the caller's ID: `set_config('app.user_id', ...)`. This happens on every opening, because connections are reused.
3. `PolicyService` asks only for the caller's own policies. That alone gives no result.
4. PostgreSQL adds its own condition to every query on the table. If step 3 were forgotten, the result would still be empty.
5. The controller answers `404`. Before the answer leaves, `DeniedAccessMiddleware.cs` writes an audit event with the user, the endpoint, the requested ID and the correlation ID.
6. An administrator opens **Audit log** (`audit-page.ts`), filters by **Denied** and sees it.

### The claims report

`claims-report-page.ts` calls `GET /api/v1/reports/claims-summary`. `ClaimsReport.cs` runs the function `claims_summary` in PostgreSQL or the procedure `dbo.ClaimsSummary` in SQL Server. Both return totals per policy type. Administrators cannot open single claims, neither through the API nor through the database rules. In PostgreSQL the function runs with the owner's rights, checks the role itself, and hands out sums only.

### Two databases

| | PostgreSQL | SQL Server |
|---|---|---|
| Selected by | Default | `Database:Provider` = `SqlServer` |
| Migrations | `Migrations.Postgres` | `Migrations.SqlServer` |
| Roles created by | `postgres-roles.sh` | `sqlserver-roles.sql` |
| Limited role for the API, append-only audit log | Yes | Yes |
| Row-level security | Yes | No. The application's two checks are the only ones. |
| Tests | All | All except those marked `Database=Postgres` |

### Database

| New | Contents |
|---|---|
| `AuditEvents` | Time, user ID, action, record type and ID, outcome, details, correlation ID. No names, addresses or tokens. |
| `app_user_id()`, `app_user_has_role()` | Who is asking, and whether they have a role right now |
| Policies on six tables | Which rows each user may read, add and change |
| Triggers on `Claims` and `Policies` | Which columns each role may change |

A business change and its audit event are saved in one transaction, so there is never one without the other.

### Security decisions

| Threat | Options | Choice | Code | Test |
|---|---|---|---|---|
| A developer forgets the ownership filter | Code review; global filters in EF Core; rules in the database | Rules in the database | `DatabaseDepth` migration | `Without_the_application_checks_the_database_still_hides_the_record` |
| A pooled connection still carries the previous user | Reset on return; set on every opening | Set on every opening, also to "nobody" | `RowSecurityInterceptor.cs` | `A_pooled_connection_does_not_remember_the_previous_user` |
| A mistake lets customers change their claim's status or their coverage | Row rules only; rules plus column checks | Rules per command, and triggers that compare old and new | `DatabaseDepth` migration | `A_customer_cannot_decide_or_improve_their_own_records` |
| Someone covers their tracks | Trust the code; no `UPDATE` or `DELETE` permission | No permission | Grants in both migrations | `Evidence_cannot_be_changed_or_removed` |
| Nobody notices someone trying IDs | Log in each controller; one central place | One central place for all `403` and `404` | `DeniedAccessMiddleware.cs` | `Asking_for_someone_elses_policy_leaves_a_trace` |
| The audit log itself leaks personal data | Store names; store IDs | IDs. Names are looked up when an administrator reads the log. | `AuditEvent.cs` | `The_stored_log_contains_no_personal_data_or_secrets` |
| A role was taken away, but the token still names it | Accept 10 minutes; ask the database | PostgreSQL reads the current role for these tables | `app_user_has_role` | `Losing_a_role_takes_effect_before_the_access_token_expires` |

### What row-level security does not do

It catches **mistakes in the application**: a forgotten filter, a wrong condition. It does **not** stop an attacker who can run any SQL on the API's connection. The API sets `app.user_id` itself, so that attacker can name any user, and the API's role may write `UserRoles`. What still holds against such an attacker is the grants: they cannot change tables, switch the rules off, or edit the audit log.

### Try it

```bash
docker compose exec postgres psql -U policyhub policyhub
```

```sql
-- Become a customer who has a policy, then switch to the API's limited role.
SELECT set_config('app.user_id', c."UserId"::text, false)
FROM "Policies" p JOIN "Customers" c ON c."Id" = p."CustomerId" WHERE p."Status" <> 'Draft' LIMIT 1;
SET ROLE policyhub_app;
SELECT "Number" FROM "Policies";                     -- only that customer's policies
SELECT set_config('app.user_id', '', false);
SELECT "Number" FROM "Policies";                     -- nothing
DELETE FROM "AuditEvents";                           -- permission denied
```

SQL Server instead of PostgreSQL (on an ARM Mac it runs under emulation and is slow; Codespaces is faster):

```bash
docker compose down
docker compose -f docker-compose.yml -f docker-compose.sqlserver.yml up --build --wait
```

The query improvement, with plans and numbers, is in [query-tuning.md](query-tuning.md).

## Phase 6: hardening

**Built:** two-step sign-in with an authenticator app and recovery codes, required for administrators; a [threat model](threat-model.md); a scan of the container images; a weekly ZAP scan. Accessibility checks with axe have run in the browser tests since phase 2 and cover the new screens too.

### From screen to database and back: signing in with a second step

1. `login-page.ts` sends email and password as before. `PasswordCheck.cs` checks them.
2. The account has a row in `MfaSettings`, so `AuthService.SignInAsync` starts no session. The answer is `202` with a **challenge**: a signed note that says "this user's password was right", valid for five minutes.
3. The page shows the second step. The user types the six digits from their app, or a recovery code.
4. `POST /api/v1/auth/login/mfa` carries the challenge and the code. `MfaChallenges.cs` checks the note.
5. `MfaService.VerifyAsync` counts the attempt first, then compares the code. Six digits go to `Totp.cs`, sixteen characters are looked up among the recovery codes.
6. The code is marked as used in one `UPDATE` that matches only if it was unused.
7. Now the session starts. It remembers when the second step happened (`Sessions.MfaAt`), and each access token carries that time as `mfa_at`.

### Turning it on

`security-page.ts` asks for the password, shows a QR code and asks for a first code. Only a correct code turns it on, so nobody is locked out by a failed scan. Then it shows ten recovery codes, once. All other sessions of the user end.

### What administrators notice

- Without a second factor, every administration endpoint answers `403` with the code `mfa_required`, and the web app leads to the setup page.
- Changing a role needs a code from the last 15 minutes. If it is older, a dialog asks for a new one and then repeats the request.

### Database

| New | Contents |
|---|---|
| `MfaSettings` | The encrypted secret, when it was enabled, the last used time step, failures and lock |
| `RecoveryCodes` | SHA-256 hashes, and when each one was used |
| `Sessions.MfaAt` | When the second step last happened in this session |

### Security decisions

| Threat | Options | Choice | Code | Test |
|---|---|---|---|---|
| A stolen administrator password | Recommend a second factor; require it | Require it, as part of the `Admin` policy | `SecondFactor.cs`, `AccessPolicies.cs` | `An_administrator_without_a_second_factor_can_only_set_one_up` |
| The challenge is used as an access token, or the other way round | Trust the client; mark each token | Different type and audience | `MfaChallenges.cs` | `A_correct_password_alone_gives_no_session`, `Only_a_real_challenge_is_accepted` |
| Someone sees a code and uses it again | Accept it for its 30 seconds; accept it once | Once | `MfaService.UseAuthenticatorCodeAsync` | `A_code_works_once_even_in_parallel` |
| Guessing the six digits | Share the password's failure count; separate count | Separate. Otherwise a correct password would reset it. | `MfaService.ReserveAttemptAsync` | `Entering_the_password_again_does_not_allow_more_guesses` |
| Stolen database | Plain secret; hash; encryption | AES-256-GCM with a key outside the database. A hash would not work, because the secret is needed to calculate codes. | `MfaSecretProtector` | `A_stored_secret_is_encrypted_and_bound_to_its_user` |
| An open browser at an empty desk | Trust the session; ask again | Ask again for role changes | `AdminWithRecentMfa` | `Changing_a_role_needs_a_recent_code` |
| A stolen session sets up its own second factor | Allow it; ask for the password | Ask for the password | `MfaService.BeginSetupAsync` | `Setup_needs_the_password_and_cannot_replace_an_active_factor` |
| Lost phone | Help desk; recovery codes | Ten codes, each works once | `MfaService.UseRecoveryCodeAsync` | `A_recovery_code_works_once_and_is_stored_as_a_hash` |

### Scans

| Scan | When | Fails on |
|---|---|---|
| Grype, all three images | Weekly, and when a Dockerfile or package list changes | High and critical vulnerabilities that already have a fix |
| ZAP baseline | Same | Any warning not listed in `.github/zap-rules.tsv` |

The first run found two real things. The ready-made unprivileged nginx image was two months old and had critical vulnerabilities, so `web/Dockerfile` now starts from the official image, installs updates and removes the need for root itself. And three headers that isolate the page from other sites were missing, so `web/nginx.conf.template` now sends them. The rules file explains each warning that is ignored.

ZAP looks at the public pages and their headers. It does not sign in and does not attack. The attacks are in `SecurityTests`.

### Try it

1. Sign in as the administrator and follow the link to set up two-step sign-in.
2. Sign out and in again. Enter the code, then try to use the same code a second time.
3. Look at what is stored:

```bash
docker compose exec postgres psql -U policyhub policyhub -c 'SELECT "EnabledAt", "LastUsedStep", "FailedAttempts", length("ProtectedSecret") FROM "MfaSettings"'
```

The browser tests set up the administrator's second factor themselves and keep the secret in `web/.e2e-admin.json`, which Git ignores. If you have already set it up by hand, run them against an empty database.

## Phase 7: release

**Built:** everything that a deployment to Azure needs, and demo data. **Not done:** the deployment itself. No Azure resource exists. See [deployment.md](deployment.md) for the guide and [demo-video.md](demo-video.md) for the video script.

### From commit to running app

1. A person starts the workflow `deploy.yml` and types `deploy`. Nothing else can start it.
2. GitHub issues a signed token that names the repository and the branch. Azure trusts it for `main` of this repository only (`foundation.bicep`), so no Azure password is stored in GitHub.
3. The workflow builds the same Dockerfiles as Docker Compose and pushes the images.
4. `platform.bicep` creates the network, the database without a public address, and two jobs.
5. The job `database-setup` runs `postgres-roles.sh`, the same script as in Docker Compose. The job `migrate` applies the migrations.
6. `app.bicep` starts nginx and the API side by side. Only nginx can be reached from outside.
7. Both fetch their secrets from Key Vault with a managed identity.

### What differs from Docker Compose

| | Docker Compose | Azure |
|---|---|---|
| Secrets | `.env` | Key Vault. Each identity can read only its own. |
| nginx finds the API at | `api:8080` | `localhost:8081` (`API_ADDRESS`) |
| Client address comes from | The connection | The last entry that the ingress adds (`TRUSTED_PROXY`) |
| Database connection | Unencrypted, inside one Docker network | TLS with a checked certificate |
| Documents | Docker volume | Azure file share, reachable from the app's subnet only |

### Demo data

`DemoData.cs` in the migrator adds seven people, seven policies and five claims. It uses the same domain methods as the API, so every record is one the app could have produced. It runs only when the environment is Development **and** a demo password is set.

### Security decisions

| Threat | Options | Choice | Code | Test |
|---|---|---|---|---|
| A stolen Azure password in GitHub | Stored secret; federated sign-in | Federated: a token per run, for one branch | `foundation.bicep`, `deploy.yml` | None; not deployed |
| The app can read the owner's database password | One identity for all; one per task | One for the app, one for the two jobs | `foundation.bicep` | None; not deployed |
| The database is attacked from the internet | Firewall rules; no public address | No public address | `platform.bicep`, `database.bicep` | None; not deployed |
| Invented client addresses beat the rate limit | Use the whole header; the last entry only | The last entry, and only from a trusted proxy | `nginx.conf.template` | Tried by hand with the Azure layout: 12 sign-ins with changing first entries were stopped at the 11th |
| Demo accounts with a shared password reach production | A note in the guide; refuse in code | Refuse in code | `DemoData.cs` | `Demo_accounts_never_reach_production` |
| Someone deploys by accident | Deploy on every merge; by hand | By hand, with a typed confirmation | `deploy.yml` | None |

### Try it

```bash
docker compose -f docker-compose.yml -f docker-compose.demo.yml up --build --wait
```

Then sign in as `carla@demo.example.test` with the password from `grep DEMO_PASSWORD .env`.
