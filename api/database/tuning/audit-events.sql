-- Measures the audit log query of docs/query-tuning.md. Everything happens in one transaction that is
-- rolled back at the end, so the database stays as it was. Needs a user in the role Admin.
--
--   docker compose exec -T postgres psql -U policyhub policyhub < api/database/tuning/audit-events.sql
\set ON_ERROR_STOP 1
\pset format unaligned
\pset tuples_only on
\set query 'SELECT * FROM "AuditEvents" WHERE "Outcome" = ''Denied'' ORDER BY "OccurredAt" DESC, "Id" DESC LIMIT 20'
\set count 'SELECT count(*) FROM "AuditEvents" WHERE "Outcome" = ''Denied'''

BEGIN;
INSERT INTO "AuditEvents" ("Id", "OccurredAt", "UserId", "Action", "Outcome")
SELECT gen_random_uuid(), now() - n * interval '1 minute', gen_random_uuid(), 'GET api/v1/policies/{id:guid}',
    CASE WHEN n % 100 = 0 THEN 'Denied' ELSE 'Succeeded' END
FROM generate_series(1, 500000) n;

SELECT set_config('app.user_id', ur."UserId"::text, true) AS admin
FROM "UserRoles" ur JOIN "Roles" r ON r."Id" = ur."RoleId" WHERE r."Name" = 'Admin' LIMIT 1 \gset

\echo '=== 1. Before: no index, role checked for each row'
DROP INDEX "IX_AuditEvents_OccurredAt_Id", "IX_AuditEvents_Outcome_OccurredAt_Id";
ALTER POLICY admins_read ON "AuditEvents" USING (app_user_has_role('Admin'));
ANALYZE "AuditEvents";
SET LOCAL ROLE policyhub_app;
EXPLAIN (ANALYZE, BUFFERS) :query;
EXPLAIN (ANALYZE, BUFFERS) :count;
RESET ROLE;

\echo '=== 2. Role checked once per query'
ALTER POLICY admins_read ON "AuditEvents" USING ((SELECT app_user_has_role('Admin')));
SET LOCAL ROLE policyhub_app;
EXPLAIN (ANALYZE, BUFFERS) :query;
EXPLAIN (ANALYZE, BUFFERS) :count;
RESET ROLE;

\echo '=== 3. After: with the index on Outcome, OccurredAt, Id'
CREATE INDEX "IX_AuditEvents_Outcome_OccurredAt_Id" ON "AuditEvents" ("Outcome", "OccurredAt", "Id");
SET LOCAL ROLE policyhub_app;
EXPLAIN (ANALYZE, BUFFERS) :query;
EXPLAIN (ANALYZE, BUFFERS) :count;
RESET ROLE;

\echo '=== The unfiltered list, without and with an index on OccurredAt, Id'
\set unfiltered 'SELECT * FROM "AuditEvents" ORDER BY "OccurredAt" DESC, "Id" DESC LIMIT 20'
SET LOCAL ROLE policyhub_app;
EXPLAIN (ANALYZE, BUFFERS) :unfiltered;
RESET ROLE;
CREATE INDEX "IX_AuditEvents_OccurredAt_Id" ON "AuditEvents" ("OccurredAt", "Id");
SET LOCAL ROLE policyhub_app;
EXPLAIN (ANALYZE, BUFFERS) :unfiltered;
RESET ROLE;
ROLLBACK;
