# Walkthrough

## Reading order

1. `api/src/SecurePolicyHub.Api/Program.cs`: startup. The top half registers services, the bottom half orders the middleware.
2. `api/src/SecurePolicyHub.Api/Controllers/SystemController.cs`: the smallest complete endpoint.
3. `api/src/SecurePolicyHub.Application/IDatabaseProbe.cs`, then `DatabaseProbe.cs` in Infrastructure: an interface in an inner layer, implemented in an outer one.
4. `api/src/SecurePolicyHub.Api/Middleware/`: code that runs for every request.
5. `api/tests/SecurePolicyHub.TestSupport/ApiFactory.cs`: how tests start the real API with a real database.
6. `web/src/app/features/status/status-page.ts`: the screen that calls the endpoint.
7. `docker-compose.yml` and `web/nginx.conf`: how the parts connect.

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
| Maven parent POM | `Directory.Build.props`, `Directory.Packages.props` | `api/` |

Service lifetimes differ from Spring's default singleton. **Singleton** lives as long as the app, **scoped** for one request, **transient** for each use. `DbContext` is scoped, because it tracks the changes of one unit of work and is not thread-safe.

## Interview questions

**Why does middleware order matter?** Each piece wraps the ones after it. The correlation ID comes before error handling so that errors carry it, and headers are attached when the response starts so that error responses get them too.

**Does CORS protect the API?** No. It tells browsers which websites may read responses. `curl` ignores it. Every endpoint must still check the caller.

**Why not test with an in-memory database?** It does not enforce relational rules or run real SQL, so tests can pass while production fails.

**What is the difference between live and ready?** Live means the process responds; if not, restart it. Ready means it can serve traffic, including reaching the database; if not, send traffic elsewhere.

**How do the Angular types stay correct?** The API build writes an OpenAPI file, and TypeScript types are generated from it. CI regenerates both and fails if they differ from the committed files.
