# Security controls

Only controls that exist today are listed. Tests are in `api/tests/SecurePolicyHub.SecurityTests` unless noted.

| Risk | Control | Code | Test that attacks it |
|---|---|---|---|
| Error messages reveal code or secrets (API8) | Generic Problem Details with a correlation ID | `Program.cs` | `MisconfigurationTests.An_unexpected_error_reveals_nothing_about_the_code` |
| Another website reads API responses (API8) | CORS allows exact origins from configuration | `Program.cs` | `MisconfigurationTests.Other_origins_get_no_cors_permission` |
| Framing, content sniffing, script injection (API8) | Security headers on every API response | `SecurityHeadersMiddleware.cs` | `MisconfigurationTests.Every_response_carries_security_headers` |
| Cross-site scripting in the web app | Content Security Policy with a new nonce per page load | `web/nginx.conf.template` | CI job "Clean clone starts with Docker Compose" checks that the header is sent and the nonce is filled in |
| Forged log entries | Correlation IDs accepted only in a strict format | `CorrelationIdMiddleware.cs` | `MisconfigurationTests.A_suspicious_correlation_id_is_replaced` |
| API documentation exposed in production (API9) | OpenAPI and Scalar are mapped in Development only | `Program.cs` | `MisconfigurationTests.Api_documentation_is_not_served_in_production` |
| Faked client address | `X-Forwarded-For` trusted only from the configured network | `Program.cs` | `RateLimitTests.A_faked_forwarding_header_does_not_give_a_fresh_allowance` |
| Forged or changed access token (API2) | ES256 signature; algorithm, type, issuer, audience and expiry are all fixed by the server | `JwtBearerSetup.cs` | `ForgedTokenTests` (one wrong thing at a time) |
| Stolen refresh token (API2) | Each token works once. A second use ends the session. | `AuthService.RefreshAsync` | `BrokenAuthenticationTests.Replaying_a_used_refresh_token_ends_the_whole_session`, `Parallel_use_of_one_refresh_token_...` |
| Stolen database (API2) | Passwords as PBKDF2 hashes, refresh tokens as SHA-256 hashes | `InfrastructureServices.cs`, `AuthService.cs` | `BrokenAuthenticationTests.The_database_holds_only_a_hash_of_the_refresh_token` |
| Password guessing (API2) | Account locks for 15 minutes after 5 failures, counted before the password is checked | `PasswordCheck.cs` | `BrokenAuthenticationTests.Parallel_guesses_cannot_get_past_the_lockout` |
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
| Approving a large claim alone (API6) | Above $10,000 two different adjusters must approve. A unique index backs the rule. | `Claim.cs`, `ClaimTables.cs` | `BusinessFlowTests.One_adjuster_cannot_approve_a_large_claim_alone`, `Parallel_approvals_by_one_adjuster_count_once` |
| Deciding your own claim | Adjusters never see claims they filed as customers | `ClaimService.VisibleTo`, `ClaimAccess.cs` | `BusinessFlowTests.An_adjuster_cannot_handle_a_claim_...`, `ClaimAccessTests` (unit) |
| Parallel claims exceed the coverage (API6) | Check and booking are one `UPDATE`; a `CHECK` constraint backs it | `ClaimService.ReserveCoverageAsync`, `PolicyTables.cs` | `BusinessFlowTests.Parallel_claims_cannot_exceed_the_coverage` |
| One claim filed twice | `Idempotency-Key`, unique per customer. Another body with the same key is refused. | `ClaimService.SubmitAsync` | `BusinessFlowTests.Sending_one_claim_many_times_...`, `A_key_cannot_be_reused_for_another_claim` |
| Malicious upload | Type decided by the first bytes, 5 MB and 10 files at most, random storage name, download only | `DocumentCheck.cs`, `FileDocumentStore.cs` | `MaliciousUploadTests` |
| Stored cross-site scripting | Angular shows user text as text; Content Security Policy as a second layer | `claim-detail-page.ts`, `nginx.conf.template` | `web/e2e/claims.spec.ts` |
| Secrets or personal data in logs | Logs hold IDs only | `AuthService.cs` | `BrokenAuthenticationTests.Logs_contain_no_password_token_or_email` |
| Attacker controls the API's database connection | The API's role cannot change tables, roles or migration history | `postgres-roles.sh`, grants in each migration | `DatabaseRoleTests` |
| A query without an ownership filter (API1) | PostgreSQL row-level security on six tables | `DatabaseDepth` migration, `RowSecurityInterceptor.cs` | `RowLevelSecurityTests` (removes the application's checks and tries the attack, with and without row security) |
| The wrong columns change | Triggers limit which columns each role may change in claims and policies (PostgreSQL) | `DatabaseDepth` migration | `RowLevelSecurityTests.A_customer_cannot_decide_or_improve_their_own_records` |
| Missing or altered evidence | Audit log. The API's role can add and read events, not change or delete them. | `AuditLog.cs`, grants in both migrations | `AuditTests`, `DatabaseRoleTests.Evidence_cannot_be_changed_or_removed` |
| Refused access goes unnoticed | Every `403` and `404` of a signed-in caller becomes an audit event | `DeniedAccessMiddleware.cs` | `AuditTests.Asking_for_someone_elses_policy_leaves_a_trace` |
| SQL injection in the report | Typed parameters into a function or stored procedure without dynamic SQL | `ClaimsReport.cs` | `ClaimsReportTests.An_unusable_period_is_refused` (integration) |
| Stolen password (API2) | Second factor: authenticator code or recovery code, each accepted once, with its own lockout. Administrators must have one. | `MfaService.cs`, `SecondFactor.cs` | `MfaTests`, `TotpTests` (unit), `web/e2e/mfa.spec.ts` |
| Unattended administrator session | Role changes need a code from the last 15 minutes | `AccessPolicies.AdminWithRecentMfa` | `MfaTests.Changing_a_role_needs_a_recent_code` |
| Stolen database contains authenticator secrets | AES-256-GCM, key in the configuration, bound to the user | `Mfa.cs` | `MfaTests.A_stored_secret_is_encrypted_and_bound_to_its_user` |
| Known vulnerabilities in the images | Weekly scan with Grype | `security-scans.yml` | The scan itself |
| A header or page setting gets lost | Weekly ZAP baseline scan | `security-scans.yml` | The scan itself |
| Demo accounts reach production | Added only in Development and only with a password set | `DemoData.cs` | `MigratorTests.Demo_accounts_never_reach_production` (integration) |
| Stolen deployment password | None exists. GitHub signs in to Azure with a token per run, for `main` only. | `infra/foundation.bicep`, `deploy.yml` | None; not deployed yet |
| Mistakes in the Azure files | Compiled with warnings as errors, scripts checked with ShellCheck | `ci.yml` | The CI job itself |
| Known vulnerable packages | The build fails on a vulnerable NuGet package, indirect ones included | `Directory.Packages.props` | The build itself |
| Container break-out | Unprivileged users, no Linux capabilities, read-only API file system | `docker-compose.yml`, Dockerfiles | None; checked by reading |
| Leaked secrets in the repository | `.env` is generated with random values and ignored by Git | `scripts/init-env.sh` | None; checked by reading |
| Compromised build step | GitHub Actions pinned to commit hashes, read-only token | `.github/workflows/ci.yml` | None; checked by reading |

The reasoning behind these controls is in the [threat model](threat-model.md).

## To enable when the repository is public

CodeQL and GitHub secret scanning are free for public repositories. On a private repository they need a paid plan, so they are not set up yet.

## Known limits

- **Registration shows whether an address is taken.** The usual fix is to always give the same answer and to send the details by email: a confirmation link to a new address, a notice to a known one. The app has no email service, and the same answer without an email would leave a real user stuck. The strict rate limit slows down anyone who tries a list of addresses.
- **An access token works until it expires**, up to 10 minutes after signing out or a role change. On PostgreSQL, a removed role already stops working for customer, policy, claim and audit data. Checking the database on every request would close that gap and cost a query each time.
- **Anyone can lock an account for 15 minutes** by failing five times on purpose. Existing sessions keep working.
- **A new administrator starts without a second factor.** Whoever signs in first with the password sets it up. That is true for the generated account and for a user who was just promoted.
- **Authenticator codes can be phished.** A fake website can pass on a code within its 30 seconds. Passkeys would prevent that, because they are bound to the real address.
- **Nobody can reset a lost second factor.** A user without phone and recovery codes needs someone with access to the database.
- **The encryption key for authenticator secrets cannot be changed** without setting up every second factor again.
- **Rate limits are counted in memory**, per API instance. Several instances would need a shared store.
- **Passwords are not compared with lists of leaked ones.**
- **Row-level security stops mistakes, not an attacker with full control of the API's database connection.** The API names the current user itself and may write `UserRoles`. Such an attacker could act as anyone. They still could not edit the audit log or switch the rules off.
- **Row-level security exists in PostgreSQL only.** On SQL Server the application's two checks are the only ones.
- **Adjusters can see slightly more at database level than in the application:** any claim that has a decision, not only those waiting for a second one. The order of the steps in a claim's life is checked by the application, not the database.
- **The audit log has no end.** Nothing archives old events, and whoever owns the tables could still change them. Copying events to a separate system would close that gap.
- **Uploaded files are not scanned for viruses.** The check proves that a file starts like a PDF or image, not that it is harmless. A real system would pass each file to a scanner before anyone can open it.
- **Two approvals do not stop two people who plan it together.**
- **A claim waits if its reviewer leaves.** Nobody can take over a claim from another adjuster yet.
- **Paying only records the fact.** There is no connection to a payment system.
- **Old sessions are not deleted yet.** They are unusable, but the rows stay.
