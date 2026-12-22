# 3. PostgreSQL first, SQL Server second

**Context.** The project should show both databases, but be easy to run on any machine, including ARM laptops.

**Options.** SQL Server only, PostgreSQL only, or both from one EF Core model.

**Decision.** PostgreSQL is the default. SQL Server support is planned for phase 5 with its own migrations, tested in CI.

**Trade-off.** Two sets of migrations to maintain, and features found in only one database need separate handling.
