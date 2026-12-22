# Architecture

## Containers

```mermaid
flowchart LR
  B[Browser] -->|port 8081| W[web: nginx + Angular files]
  W -->|/api| A[api: ASP.NET Core, port 8080]
  A -->|port 5432| P[(PostgreSQL)]
```

Only `web` is published to the host. The API and the database are reachable only inside the Docker network. The browser sees one address, so the Angular app needs no CORS permission in this setup.

## Layers

```mermaid
flowchart TD
  Api --> Infrastructure --> Application --> Domain
  Api --> Migrations.Postgres --> Infrastructure
```

| Project | Holds | May depend on |
|---|---|---|
| `Domain` | Business rules in plain C# | Nothing |
| `Application` | Use cases and the interfaces they need | Domain |
| `Infrastructure` | EF Core and everything that talks to the outside | Application |
| `Migrations.Postgres` | Database schema changes | Infrastructure |
| `Api` | HTTP: controllers, middleware, startup | All |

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
  M->>C: SystemController
  C->>D: IDatabaseProbe
  D-->>C: reachable
  C-->>B: JSON
```
