# Walkthrough

## Reading order

1. `api/src/SecurePolicyHub.Api/Program.cs`: startup. The top half registers services, the bottom half orders the middleware.
2. `api/src/SecurePolicyHub.Api/Controllers/SystemController.cs`: the smallest complete endpoint.
3. `api/src/SecurePolicyHub.Application/IDatabaseProbe.cs`, then `DatabaseProbe.cs` in Infrastructure: an interface in an inner layer, implemented in an outer one.
4. `api/src/SecurePolicyHub.Api/Middleware/`: code that runs for every request.
5. `api/tests/SecurePolicyHub.TestSupport/ApiFactory.cs`: how tests start the real API with a real database.
6. `web/src/app/features/status/status-page.ts`: the screen that calls the endpoint.
7. `docker-compose.yml` and `web/nginx.conf`: how the parts connect.

Then, for phase 2:

8. `web/src/app/core/auth/`: service, interceptor and guards.
9. `api/src/SecurePolicyHub.Api/Controllers/AuthController.cs` and `Security/`: cookie, origin check, policies, rate limits.
10. `api/src/SecurePolicyHub.Infrastructure/Identity/AuthService.cs`: the heart of the phase. Read `RefreshAsync` slowly.
11. `api/tests/SecurePolicyHub.SecurityTests/`: `BrokenAuthenticationTests`, `ForgedTokenTests`, `RoleMatrixTests`.
12. `api/src/SecurePolicyHub.Migrator/` and `api/database/postgres-roles.sh`: who may change the schema.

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
| `@ControllerAdvice` | `IExceptionHandler` | `RuleViolationHandler.cs` |
| `@Transactional` | `BeginTransactionAsync`, or one `SaveChangesAsync` | `AuthService.cs` |
| `@Modifying @Query("update ...")` | `ExecuteUpdateAsync` | `AuthService.cs` |
| Flyway | EF Core migrations, run by our `Migrator` | `Migrations.Postgres` |
| Bean Validation `@NotBlank`, `@Size` | Data annotations `[Required]`, `[StringLength]` | `AuthController.cs` |
| Java `record` | C# `record` | Request and response types |
| Maven parent POM | `Directory.Build.props`, `Directory.Packages.props` | `api/` |

Service lifetimes differ from Spring's default singleton. **Singleton** lives as long as the app, **scoped** for one request, **transient** for each use. `DbContext` is scoped, because it tracks the changes of one unit of work and is not thread-safe.

## Interview questions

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
