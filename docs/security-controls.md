# Security controls

Only controls that exist today are listed. Tests are in `api/tests/SecurePolicyHub.SecurityTests` unless noted.

| Risk | Control | Code | Test that attacks it |
|---|---|---|---|
| Error messages reveal code or secrets (API8) | Generic Problem Details with a correlation ID | `Program.cs` | `MisconfigurationTests.An_unexpected_error_reveals_nothing_about_the_code` |
| Another website reads API responses (API8) | CORS allows exact origins from configuration | `Program.cs` | `MisconfigurationTests.Other_origins_get_no_cors_permission` |
| Framing, content sniffing, script injection (API8) | Security headers on every API response | `SecurityHeadersMiddleware.cs` | `MisconfigurationTests.Every_response_carries_security_headers` |
| Cross-site scripting in the web app | Content Security Policy with a new nonce per page load | `web/nginx.conf` | CI job "Clean clone starts with Docker Compose" checks that the header is sent and the nonce is filled in |
| Forged log entries | Correlation IDs accepted only in a strict format | `CorrelationIdMiddleware.cs` | `MisconfigurationTests.A_suspicious_correlation_id_is_replaced` |
| API documentation exposed in production (API9) | OpenAPI and Scalar are mapped in Development only | `Program.cs` | `MisconfigurationTests.Api_documentation_is_not_served_in_production` |
| Faked client address | `X-Forwarded-For` trusted only from the configured network | `Program.cs` | `RateLimitTests.A_faked_forwarding_header_does_not_give_a_fresh_allowance` |
| Forged or changed access token (API2) | ES256 signature; algorithm, type, issuer, audience and expiry are all fixed by the server | `JwtBearerSetup.cs` | `ForgedTokenTests` (one wrong thing at a time) |
| Stolen refresh token (API2) | Each token works once. A second use ends the session. | `AuthService.RefreshAsync` | `BrokenAuthenticationTests.Replaying_a_used_refresh_token_ends_the_whole_session`, `Parallel_use_of_one_refresh_token_...` |
| Stolen database (API2) | Passwords as PBKDF2 hashes, refresh tokens as SHA-256 hashes | `InfrastructureServices.cs`, `AuthService.cs` | `BrokenAuthenticationTests.The_database_holds_only_a_hash_of_the_refresh_token` |
| Password guessing (API2) | Account locks for 15 minutes after 5 failures, counted before the password is checked | `AuthService.ReserveAttemptAsync` | `BrokenAuthenticationTests.Parallel_guesses_cannot_get_past_the_lockout` |
| Finding out who has an account, at sign-in (API2) | Same answer and same hashing work for unknown, wrong and locked | `AuthService.SignInAsync` | `BrokenAuthenticationTests.An_unknown_user_a_wrong_password_and_a_locked_account_look_the_same`, `An_unknown_user_costs_as_much_hashing_...` |
| Script steals the session | Access token in memory only, refresh token in an `HttpOnly` cookie | `auth.service.ts`, `RefreshCookie.cs` | `web/e2e/login.spec.ts` reads every storage a script can reach |
| Cross-site request forgery | `SameSite=Strict` cookie and an exact `Origin` check on refresh and logout | `RequireTrustedOriginAttribute.cs` | `BrokenAuthenticationTests.Another_website_cannot_use_the_refresh_cookie` |
| Too many requests (API4) | Limits per address for passwords and per user for everything; `429` with `Retry-After`; page size capped | `RateLimits.cs`, `PageQuery` | `RateLimitTests` |
| Using another role's function (API5) | Every endpoint names a policy; one that does not is closed to everybody | `AccessPolicies.cs` | `RoleMatrixTests` (every endpoint with every role; fails on an unlisted endpoint) |
| Setting hidden fields (API3) | Separate request types; unknown JSON fields are refused | `Program.cs`, `AuthController.cs` | `BrokenAuthenticationTests.Registration_cannot_choose_a_role` |
| Reading or changing someone else's record (API1, BOLA) | Queries limited to the caller, then a second check on the loaded record. `404` either way. | `PolicyService.VisibleTo`, `PolicyAccess.cs` | `BrokenObjectLevelAuthorizationTests`, `PolicyAccessTests` (unit) |
| Setting hidden fields on a policy (API3) | Requests have no status, owner or number. Unknown fields are refused. | `PoliciesController.cs` | `MassAssignmentTests` |
| SQL injection | EF Core sends values as parameters. Sort columns are an enum. | `PolicyService.cs` | `InjectionTests` |
| Two people overwrite each other's edit | A version number in every change; the slower one gets `409` | `Policy.Version`, `PolicyService.UpdateAsync` | `PolicyEndpointTests.Of_many_simultaneous_edits_exactly_one_wins` (integration) |
| Skipping a step, such as activating a draft | Status changes only through methods that check the current status | `Policy.cs` | `PolicyTests.Each_action_works_from_one_status_only` (unit) |
| Nobody left who can administer the system | The last administrator cannot be removed, checked in a serializable transaction | `UserAdministration.ChangeRoleAsync` | `LastAdminTests` |
| Secrets or personal data in logs | Logs hold IDs only | `AuthService.cs` | `BrokenAuthenticationTests.Logs_contain_no_password_token_or_email` |
| Attacker controls the API's database connection | The API's role cannot change tables, roles or migration history | `postgres-roles.sh`, grants in each migration | `DatabaseRoleTests` |
| Known vulnerable packages | The build fails on a vulnerable NuGet package, indirect ones included | `Directory.Packages.props` | The build itself |
| Container break-out | Unprivileged users, no Linux capabilities, read-only API file system | `docker-compose.yml`, Dockerfiles | None; checked by reading |
| Leaked secrets in the repository | `.env` is generated with random values and ignored by Git | `scripts/init-env.sh` | None; checked by reading |
| Compromised build step | GitHub Actions pinned to commit hashes, read-only token | `.github/workflows/ci.yml` | None; checked by reading |

## To enable when the repository is public

CodeQL and GitHub secret scanning are free for public repositories. On a private repository they need a paid plan, so they are not set up yet.

## Known limits

- **Registration shows whether an address is taken.** The usual fix is to always give the same answer and to send the details by email: a confirmation link to a new address, a notice to a known one. The app has no email service, and the same answer without an email would leave a real user stuck. The strict rate limit slows down anyone who tries a list of addresses.
- **An access token works until it expires**, up to 10 minutes after signing out or a role change. Checking the database on every request would close that gap and cost a query each time.
- **Anyone can lock an account for 15 minutes** by failing five times on purpose. Existing sessions keep working.
- **Rate limits are counted in memory**, per API instance. Several instances would need a shared store.
- **Passwords are not compared with lists of leaked ones.**
- **Old sessions are not deleted yet.** They are unusable, but the rows stay.
