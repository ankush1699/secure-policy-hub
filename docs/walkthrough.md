# Walkthrough

## Reading order

1. `api/src/SecurePolicyHub.Api/Program.cs`: startup. The top half registers services, the bottom half orders the middleware.
2. `api/src/SecurePolicyHub.Api/Controllers/SystemController.cs`: the smallest complete endpoint.
3. `api/src/SecurePolicyHub.Application/IDatabaseProbe.cs`, then `DatabaseProbe.cs` in Infrastructure: an interface in an inner layer, implemented in an outer one.
4. `api/src/SecurePolicyHub.Api/Middleware/`: code that runs for every request.
5. `api/tests/SecurePolicyHub.TestSupport/ApiFactory.cs`: how tests start the real API with a real database.
6. `web/src/app/features/status/status-page.ts`: the screen that calls the endpoint.
7. `docker-compose.yml` and `web/nginx.conf.template`: how the parts connect.

Then, for phase 2:

8. `web/src/app/core/auth/`: service, interceptor and guards.
9. `api/src/SecurePolicyHub.Api/Controllers/AuthController.cs` and `Security/`: cookie, origin check, policies, rate limits.
10. `api/src/SecurePolicyHub.Infrastructure/Identity/AuthService.cs`: the heart of the phase. Read `RefreshAsync` slowly.
11. `api/tests/SecurePolicyHub.SecurityTests/`: `BrokenAuthenticationTests`, `ForgedTokenTests`, `RoleMatrixTests`.
12. `api/src/SecurePolicyHub.Migrator/` and `api/database/postgres-roles.sh`: who may change the schema.

Then, for phase 3:

13. `api/src/SecurePolicyHub.Domain/Policies/Policy.cs`: the rules, in plain C#.
14. `api/src/SecurePolicyHub.Infrastructure/Policies/PolicyService.cs`: start with `VisibleTo`, then `UpdateAsync`.
15. `api/src/SecurePolicyHub.Api/Controllers/PoliciesController.cs` and `Security/PolicyAccess.cs`.
16. `api/tests/SecurePolicyHub.SecurityTests/BrokenObjectLevelAuthorizationTests.cs`: the attack this phase is about.

Then, for phase 4:

17. `api/src/SecurePolicyHub.Domain/Claims/Claim.cs`: the state machine and the two-person rule.
18. `api/src/SecurePolicyHub.Infrastructure/Claims/ClaimService.cs`: `SubmitAsync` and `ReserveCoverageAsync`, slowly.
19. `api/src/SecurePolicyHub.Application/Claims/DocumentCheck.cs`: what counts as a PDF.
20. `api/tests/SecurePolicyHub.SecurityTests/BusinessFlowTests.cs`: the races.
21. `web/src/app/features/claims/claim-detail-page.ts`: buttons that come from the API.

Then, for phase 5:

22. `api/src/SecurePolicyHub.Migrations.Postgres/Migrations/*_DatabaseDepth.cs`: the row rules. The most important SQL in the project.
23. `api/src/SecurePolicyHub.Infrastructure/Database/`: provider choice, the interceptor, error codes.
24. `api/tests/SecurePolicyHub.SecurityTests/RowLevelSecurityTests.cs`: start with the first test.
25. `api/src/SecurePolicyHub.Infrastructure/Auditing/` and `Api/Middleware/DeniedAccessMiddleware.cs`.
26. `api/src/SecurePolicyHub.Migrations.SqlServer/Migrations/*_Initial.cs`: scroll to `CREATE PROCEDURE`.
27. `docs/query-tuning.md`.

Then, for phase 6:

28. `api/src/SecurePolicyHub.Infrastructure/Identity/MfaService.cs`: start with `VerifyAsync`.
29. `api/src/SecurePolicyHub.Infrastructure/Identity/Totp.cs`: the whole algorithm in 20 lines.
30. `api/src/SecurePolicyHub.Api/Security/SecondFactor.cs`: a custom authorization requirement.
31. `web/src/app/features/account/security-page.ts` and `web/src/app/shared/confirm-dialog.ts`.
32. `docs/threat-model.md`.

Then, for phase 7:

33. `api/src/SecurePolicyHub.Migrator/DemoData.cs`: the whole domain in one short story.
34. `infra/foundation.bicep`, `platform.bicep`, `app.bicep`, in this order.
35. `.github/workflows/deploy.yml`.

## If you know Spring Boot

| Spring Boot | ASP.NET Core | Where |
|---|---|---|
| `@SpringBootApplication` main class | `Program.cs` | `Api/Program.cs` |
| `@RestController`, `@GetMapping` | `[ApiController]`, `[HttpGet]` | `SystemController.cs` |
| Constructor injection of `@Service` beans | Constructor injection of registered services | `InfrastructureServices.cs` |
| Servlet filter | Middleware | `Api/Middleware/` |
| `application.yml` | `appsettings.json` plus environment variables | `Api/appsettings.json` |
| Actuator health | Health checks | `/health/live`, `/health/ready` |
| JPA / Hibernate `EntityManager` | EF Core `DbContext` | `AppDbContext.cs` |
| `@SpringBootTest` with Testcontainers | `WebApplicationFactory` with Testcontainers | `ApiFactory.cs` |
| Spring Security filter chain | Authentication and authorization middleware | `Program.cs` |
| `UserDetailsService`, `PasswordEncoder` | ASP.NET Core Identity: `UserManager`, `IPasswordHasher` | `Infrastructure/Identity/` |
| `oauth2ResourceServer().jwt()` | `AddJwtBearer` | `JwtBearerSetup.cs` |
| `@PreAuthorize("hasRole('ADMIN')")` | `[Authorize(AccessPolicies.Admin)]` | `AdminUsersController.cs` |
| `.anyRequest().denyAll()` | `FallbackPolicy` | `AccessPolicies.cs` |
| `@ControllerAdvice` | `IExceptionHandler` | `DomainErrorHandler.cs` |
| `@Transactional` | `BeginTransactionAsync`, or one `SaveChangesAsync` | `AuthService.cs` |
| `@Modifying @Query("update ...")` | `ExecuteUpdateAsync` | `AuthService.cs` |
| Flyway | EF Core migrations, run by our `Migrator` | `Migrations.Postgres` |
| Bean Validation `@NotBlank`, `@Size` | Data annotations `[Required]`, `[StringLength]` | `AuthController.cs` |
| Java `record` | C# `record` | Request and response types |
| `@Version` (optimistic locking) | `IsConcurrencyToken()` | `PolicyTables.cs` |
| `@PostAuthorize`, `PermissionEvaluator` | `AuthorizationHandler<TRequirement, TResource>` | `PolicyAccess.cs` |
| JPA Specification, Querydsl | LINQ on `IQueryable` | `PolicyService.cs` |
| `Pageable` | `PageRequest` (our own record) | `Application/Paging.cs` |
| `BigDecimal` | `decimal`, a built-in number type | `Policy.cs` |
| `@Transactional(isolation = SERIALIZABLE)` | `BeginTransactionAsync(IsolationLevel.Serializable)` | `UserAdministration.cs` |
| `MultipartFile` | `IFormFile` | `ClaimsController.cs` |
| `@RequestHeader("Idempotency-Key")` | `[FromHeader(Name = "Idempotency-Key")]` | `ClaimsController.cs` |
| `@EntityGraph`, `JOIN FETCH` | `Include`, with `AsSingleQuery` or `AsSplitQuery` | `ClaimService.cs` |
| Hibernate dialect, `spring.datasource.url` | EF Core provider: `UseNpgsql`, `UseSqlServer` | `DatabaseSelection.cs` |
| Hibernate `StatementInspector`, Hikari `connectionInitSql` | `DbConnectionInterceptor` | `RowSecurityInterceptor.cs` |
| `@Procedure`, `@Query(nativeQuery = true)` | `Database.SqlQuery<T>($"...")` | `ClaimsReport.cs` |
| `AuthorizationManager` | `IAuthorizationRequirement` with an `AuthorizationHandler` | `SecondFactor.cs` |
| `AccessDeniedHandler` | `IAuthorizationMiddlewareResultHandler` | `SecondFactorAnswer` in `SecondFactor.cs` |
| `CommandLineRunner` with `@Profile("dev")` | A class that checks `IHostEnvironment.IsDevelopment()` | `DemoData.cs` |
| Spring Cloud Azure Key Vault | Container Apps reads the vault and sets environment variables | `app.bicep` |
| `@Retryable` | A loop, here | `UserAdministration.cs` |
| Maven parent POM | `Directory.Build.props`, `Directory.Packages.props` | `api/` |

Service lifetimes differ from Spring's default singleton. **Singleton** lives as long as the app, **scoped** for one request, **transient** for each use. `DbContext` is scoped, because it tracks the changes of one unit of work and is not thread-safe.

## Questions about the design

**Why does middleware order matter?** Each piece wraps the ones after it. The correlation ID comes before error handling so that errors carry it, and headers are attached when the response starts so that error responses get them too.

**Does CORS protect the API?** No. It tells browsers which websites may read responses. `curl` ignores it. Every endpoint must still check the caller.

**Why not test with an in-memory database?** It does not enforce relational rules or run real SQL, so tests can pass while production fails.

**What is the difference between live and ready?** Live means the process responds; if not, restart it. Ready means it can serve traffic, including reaching the database; if not, send traffic elsewhere.

**How do the Angular types stay correct?** The API build writes an OpenAPI file, and TypeScript types are generated from it. CI regenerates both and fails if they differ from the committed files.

### Phase 2: login

**Why two tokens?** The access token is checked without the database, which is fast but means it cannot be taken back. So it lives for 10 minutes. The refresh token is checked in the database, lives for 7 days and can be revoked at any time.

**What happens when a refresh token is stolen?** Thief and owner now hold the same token. Whoever uses it second reveals the theft, and the session ends for both. We cannot tell who is who, so the owner has to sign in again.

**How is that safe with two requests at once?** The token is marked used by one statement: `UPDATE ... WHERE "UsedAt" IS NULL`. The database locks the row, so exactly one request changes it. Reading first and writing later would let both pass. Revocation is a flag on the `Sessions` row, so it also covers a token that is being issued at that moment.

**What is the downside of strict reuse detection?** If a response is lost on a bad network, the browser repeats an old token and the user has to sign in again. A grace period of a few seconds avoids that and gives a thief the same few seconds. This project chose the strict rule and lets browser tabs take turns.

**Why ES256 and not HS256?** With HS256, every service that checks tokens could also create them. With a key pair only the login side holds the private key.

**What is the `alg: none` attack?** The token's header names its own algorithm. A careless library believes it and accepts an unsigned token. The server must decide the algorithm, never the token.

**Why hash passwords slowly but refresh tokens quickly?** People choose guessable passwords, so each guess must be expensive. A refresh token is 256 random bits. Nobody can guess it, so SHA-256 is enough.

**Why count the attempt before checking the password?** If 100 guesses arrive together and failures are counted afterwards, all 100 see "no failures yet". Reserving the attempt first lets exactly five through.

**Why not `MapIdentityApi`?** Its built-in tokens are not JWTs, and it brings endpoints this app does not need. Identity still does the parts one should never write by hand, such as password hashing.

**Do Angular guards add security?** No. They keep users away from screens that would not work. Anyone can edit code in their own browser. The role matrix test calls the API directly for that reason.

**Why does the API not migrate the database at startup?** It would need permission to change tables all day long for something that happens once per release. Several instances would also race to do it.

### Phase 3: policies

**What is BOLA?** Broken object level authorization, also called IDOR: you are signed in, you change the ID in the address, and you see someone else's record. It is first in the OWASP API list, because a role check does not notice it. "Is a customer" is true for the attacker too.

**Why check twice?** The query is limited to the caller's records, and a handler checks the loaded record again. If someone later writes a query without the limit, the handler still refuses. PostgreSQL's row-level security is a third layer.

**Why `404` and not `403`?** `403` would confirm that the record exists.

**What is `IQueryable`?** A query that has not run yet. `VisibleTo(caller)` returns one, and filters, sorting and paging are added to it. EF Core turns the whole thing into a single SQL statement when the result is read.

**How can sorting be injected?** A column name cannot be a SQL parameter, so people build the `ORDER BY` from text. Here the caller chooses a value of an enum, and the code maps it to a property. Anything else is `400`.

**Optimistic or pessimistic locking?** Optimistic: nobody waits, and the rare loser gets `409` and reloads. A lock would block everyone while one person has a form open.

**Why is the last-administrator check in a serializable transaction?** Each of two requests sees two administrators and removes a different one. Neither changes a row the other changed, so a normal transaction notices nothing. This is called write skew. In serializable mode the database detects it and cancels one.

**Why are the rules in the domain class and not in the controller?** Every path to a status change goes through the same method. The setters are private, so forgetting the rule does not compile.

### Phase 4: claims

**How do you stop parallel claims from exceeding the coverage?** The policy row keeps a running total. One `UPDATE` raises it with the condition `total + amount <= limit`. The database locks the row, so the second request waits and then checks the new total. Adding up the claims first and inserting afterwards would let both pass.

**What is idempotency?** Doing something twice has the same effect as doing it once. If the answer to "file this claim" is lost, the client cannot know whether it worked. It sends the same key again and gets the same claim back.

**Why store a hash of the request with the key?** If the same key arrives with another amount, something is wrong. Returning the first claim silently would hide it.

**Two requests with the same key arrive at the same instant. What happens?** Both see that the key is new and both insert. The unique index lets one through. The other catches the violation, reads the winner's claim and returns that.

**How is the two-person rule enforced?** In three places: the domain class refuses a second approval by the same person, the version number lets only one of several parallel requests save, and a unique index on claim and adjuster would stop anything that got past both.

**You load a claim and its approvals. Why in one statement?** A test found this one. With two statements, another request can commit in between, so the claim is from before and the approvals from after. The version check still prevented a wrong save, but the caller got a misleading error. One statement sees one moment.

**Why not check the `Content-Type` of an upload?** The sender chooses it, like the file name. The first bytes are harder to fake and still be useful. They are not proof either, which is why files are only ever downloaded and why a real system adds a virus scanner.

**Why does the API send the list of possible actions?** Otherwise the rules exist twice, in C# and in TypeScript, and drift apart. The list is only for the screen. The API checks every step again.

### Phase 5: database depth

**What is row-level security?** The database adds a condition to every query on a table, depending on who asks. The application cannot forget it, because it is not in the application.

**How does the database know who the user is, if everyone shares one database login?** The API sets a session variable after opening each connection, and the rules read it.

**What is the danger with connection pools?** A connection is reused by the next request. If the variable were set only for signed-in users, an anonymous request could inherit the previous user. So it is set every time, also to an empty value.

**Why must the API not own the tables?** PostgreSQL does not apply the rules to a table's owner. The migrator connects as the owner, the API as another role.

**So would it stop SQL injection?** Only partly. An attacker who can run any SQL can also set the variable to another user. It is a safety net for programming mistakes. The grants are what limits an attacker.

**What is `SECURITY DEFINER`?** A function that runs with the rights of its owner, like `setuid` on Linux. The claims report uses it to return totals over rows the caller may not see. Such a function must check the caller itself and fix its `search_path`, or someone could trick it into using their own table.

**Row security limits rows. What about columns?** A rule sees the new row but cannot compare it with the old one. A `BEFORE UPDATE` trigger sees both, so triggers decide which columns each role may change.

**Why is the audit event saved in the same transaction as the change?** Otherwise a crash between the two leaves a change without a trace, or a trace of something that never happened.

**What was different on SQL Server?** Three things. Error codes for the same situations. By default readers wait for writers, so the database uses `READ_COMMITTED_SNAPSHOT`, as PostgreSQL always does. And serializable transactions use locks: two unrelated role changes at the same moment ended in a deadlock. The browser tests found that. The code now retries, which is the normal answer to a cancelled transaction.

**Why a stored procedure?** It keeps the calculation next to the data and gives the API one thing it may run. The price is logic outside the C# code, with its own tests and deployment. For most queries here LINQ is the better choice.

**Is a stored procedure safe from SQL injection?** Only if it does not build SQL from its parameters. This one does not.

**How do you read a query plan?** From the inside out. Look for a `Seq Scan` that removes many rows, a `Sort` that an index could avoid, and compare the estimated with the actual number of rows.

### Phase 6: hardening

**How do the six digits work?** The phone and the server share a secret. Both calculate an HMAC of the secret and the current 30-second step, and shorten it to six digits. Nothing is sent to the phone.

**Isn't SHA-1 broken?** For collisions, yes. HMAC does not depend on collision resistance, and SHA-1 is what every authenticator app supports.

**Why did you not use ASP.NET Core Identity's own authenticator support?** It says whether a code is right, but not which time step it belongs to. Without that a code can be used twice. RFC 6238 says a code must be accepted only once. The calculation is small and is tested against the examples in the RFC.

**Why encrypt the secret and hash the recovery codes?** A hash is better where it is possible, because nobody can reverse it. The server only compares recovery codes, so a hash is enough. It has to calculate with the secret, so it needs the original.

**Why a plain SHA-256 for recovery codes, but PBKDF2 for passwords?** People choose passwords that can be guessed, so each guess must be slow. A recovery code has 80 random bits. Nobody can try them all, fast or slow.

**Why is the second factor's failure count separate?** An attacker who has the password could otherwise sign in correctly every few guesses and reset the count.

**What is step-up authentication?** Asking again before an important action. The access token says when the second factor was last used, and the policy for role changes compares that with the clock.

**What is a threat model?** A list of what is worth protecting, who might attack it and where data crosses from one trust level to another. For each crossing you ask what could go wrong and decide: prevent it, or accept it and write that down.

**What does the ZAP baseline scan prove?** Little alone: no missing headers and no careless settings on public pages. It does not sign in, so it cannot find a broken ownership check. The security tests do that.

**A scan finds a critical vulnerability in the base image. What do you do?** Check if a fixed version exists and rebuild with it. If not, look at whether the vulnerable part is reachable here, write down the decision and check again.

### Phase 7: release

**Is it deployed?** No. The files compile and the layout was tried locally. Say so if someone asks. It is a better answer than a guess.

**What is Bicep?** A language for describing Azure resources. You write what should exist, and Azure works out what to create or change. Running it twice changes nothing the second time.

**How does GitHub sign in without a password?** GitHub signs a token that says "this is a run on `main` of this repository". Azure is set up to trust exactly that sentence and gives back a short-lived token. Nothing can leak from the repository settings.

**What is a managed identity?** An account for a program, managed by Azure. The program never sees a password for it. Here it is used to fetch images and secrets.

**Why are there two identities, one for the app and one for the jobs?** The jobs know the password that can change tables. If someone takes over the app, they cannot reach it.

**Why run migrations in a job and not when the API starts?** The API would need permission to change tables, and two copies starting together would race. A job runs once, with its own permissions, and the app is updated only if it succeeds.

**Why not deploy on every merge?** For a team with monitoring that is the goal. Here each deployment can cost money and nobody watches it, so a person decides.

**Why does the app run as a single copy?** Rate limits are counted in memory. Two copies would each allow the full number. The fix is a shared counter, for example in Redis.

**How would you update without downtime when the schema changes?** In two releases. First add the new column and write to both, then remove the old one when no running version needs it.
