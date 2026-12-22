# 7. Migrations run in their own step with their own database role

**Context.** Something has to create and change tables.

**Options.** The API migrates at startup, a person runs SQL scripts, or a separate program runs before the API.

**Decision.** A separate program, `SecurePolicyHub.Migrator`, connects as `policyhub_owner` and exits. The API connects as `policyhub_app`, which cannot change the schema. Each migration grants that role what it needs, table by table.

**Trade-off.** One more container and one more password. In return, someone who takes over the API's database connection cannot drop tables, and phase 5 can rely on row-level security, which PostgreSQL skips for the owner of a table.
