# 12. SQL Server as a second database with its own migrations

**Context.** Many .NET teams use SQL Server. PostgreSQL stays the default (ADR 3).

**Options.**

1. One set of migrations for both. The generated column types and the hand-written SQL differ, so this breaks quickly.
2. One model, one migrations project per database.

**Decision.** Option 2. `Database:Provider` selects the product. The integration and security tests run against both in CI. Only tests about PostgreSQL features are left out on SQL Server.

**Trade-off.** Every model change needs two migrations. The application code avoids features that only one of them has. The exceptions are in `Infrastructure/Database` and in the claims report.
