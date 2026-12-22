# 11. PostgreSQL enforces ownership as well

**Context.** The application checks ownership twice (ADR 8). Both checks are code that a later change can break.

**Options.**

1. Trust the two checks and their tests.
2. Global query filters in EF Core. Convenient, but `IgnoreQueryFilters` or raw SQL skips them.
3. Row-level security in PostgreSQL.

**Decision.** Option 3, on every table with customer data and on the audit log. The user's ID is set on each connection opening. The role is read from `UserRoles`, not taken from the token. Triggers limit the columns each role may change.

**Trade-off.** One extra round trip per connection opening. Rules exist in C# and in SQL and must agree; the tests run against both. It protects against mistakes, not against someone who controls the API's connection. SQL Server has a similar feature that this project does not use.
