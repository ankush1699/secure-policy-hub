# Architecture

## Containers

```mermaid
flowchart LR
  B[Browser] -->|port 8081| W[web: nginx + Angular files]
  W -->|/api| A[api: ASP.NET Core, port 8080]
  A -->|policyhub_app| P[(PostgreSQL)]
  A --> V[(documents volume)]
  M[migrate: runs once and exits] -->|policyhub_owner| P
```

Only `web` is published to the host. The API and the database are reachable only inside the Docker network. The browser sees one address, so the Angular app needs no CORS permission in this setup.

The same containers can run in Azure. [deployment.md](deployment.md) shows what changes.

## Layers

```mermaid
flowchart TD
  Api --> Infrastructure --> Application --> Domain
  Migrator --> Migrations.Postgres --> Infrastructure
  Migrator --> Migrations.SqlServer --> Infrastructure
```

| Project | Holds | May depend on |
|---|---|---|
| `Domain` | Business rules in plain C# | Nothing |
| `Application` | Use cases and the interfaces they need | Domain |
| `Infrastructure` | EF Core, ASP.NET Core Identity, token signing and everything else that talks to the outside | Application |
| `Migrations.Postgres`, `Migrations.SqlServer` | Database schema changes for each product | Infrastructure |
| `Migrator` | A small console program that updates the schema and creates the first administrator | Infrastructure, Migrations |
| `Api` | HTTP: controllers, middleware, authorization, startup | Infrastructure |

`LayerTests` fails if Domain or Application starts to depend on an outer layer, ASP.NET Core or EF Core.

## Request path

```mermaid
sequenceDiagram
  participant B as Angular
  participant N as nginx
  participant M as API middleware
  participant C as Controller
  participant D as PostgreSQL
  B->>N: GET /api/v1/system/status
  N->>M: forwards with client address
  M->>M: correlation ID, headers, error handling, CORS
  M->>M: check token, count request, check role
  M->>C: SystemController
  C->>D: IDatabaseProbe
  D-->>C: reachable
  C-->>B: JSON
```

## Sign-in and refresh

```mermaid
sequenceDiagram
  participant B as Angular
  participant A as AuthController
  participant S as AuthService
  participant D as PostgreSQL
  B->>A: POST /auth/login
  A->>S: SignInAsync
  S->>D: count the attempt, unless locked
  S->>S: verify the password hash
  opt the account has a second factor
    A-->>B: 202 with a challenge, valid for 5 minutes
    B->>A: POST /auth/login/mfa with challenge and code
    S->>D: count the attempt, then mark the code used
  end
  S->>D: insert Session and RefreshToken (hash only)
  A-->>B: access token in the body, refresh token in a cookie
  Note over B: 10 minutes later a call returns 401
  B->>A: POST /auth/refresh with the cookie
  S->>D: mark the token used, only if it was unused
  alt it was unused
    S->>D: insert the next RefreshToken
    A-->>B: new access token and cookie
  else it was used before
    S->>D: revoke the Session
    A-->>B: 401, sign in again
  end
```

## Who may see a policy

```mermaid
flowchart LR
  R[Request] --> P{Role allowed for this endpoint?}
  P -->|no| F[403]
  P -->|yes| Q[Query limited to the caller]
  Q -->|nothing found| N[404]
  Q --> H{PolicyAccessHandler: owner or agent?}
  H -->|no| N
  H -->|yes| O[Domain rules, then save if the version still matches]
  Q -.- R2[(PostgreSQL adds its own row rules to every query)]
```

Every `403` and `404` is written to the audit log. The same two checks protect claims, with `ClaimService.VisibleTo` and `ClaimAccessHandler`.

## Life of a claim

```mermaid
stateDiagram-v2
  [*] --> Submitted: customer files, coverage is reserved
  Submitted --> UnderReview: an adjuster takes it
  UnderReview --> UnderReview: first approval above $10,000
  UnderReview --> Approved: last approval needed
  UnderReview --> Rejected: coverage is released
  Approved --> Paid
```

`Claim.cs` holds these rules. Documents are stored in a volume that only the API can reach, their descriptions in PostgreSQL.

## Database changes

The API never changes the schema. It connects as `policyhub_app`, which cannot create or alter tables. The `migrate` container connects as `policyhub_owner`, applies new migrations and exits. The API starts only after it succeeds.

To add a migration after changing the model:

```bash
dotnet tool install --global dotnet-ef --version '10.0.*'
```

```bash
cd api && dotnet ef migrations add NameOfTheChange --project src/SecurePolicyHub.Migrations.Postgres --startup-project src/SecurePolicyHub.Migrator
```

The same for SQL Server:

```bash
cd api && dotnet ef migrations add NameOfTheChange --project src/SecurePolicyHub.Migrations.SqlServer --startup-project src/SecurePolicyHub.Migrator -- SqlServer
```

Then add `GRANT` statements for any new table to the migration. A table without them is closed to the API. In PostgreSQL, a table with customer data also needs row security rules.
