# Tuning one query

The audit log screen, filtered by **Denied**: the newest 20 refused requests. The table grows forever, so this query gets slower every day unless it is built for it.

```sql
SELECT * FROM "AuditEvents" WHERE "Outcome" = 'Denied' ORDER BY "OccurredAt" DESC, "Id" DESC LIMIT 20
```

Measured with 500,000 events, 1% of them denied, PostgreSQL 18 in Docker, connected as the API's role with row-level security on. The numbers come from one run on one machine. Repeat it yourself:

```bash
docker compose exec -T postgres psql -U policyhub policyhub < api/database/tuning/audit-events.sql
```

| Step | Newest 20 | Pages of 8 KB read | Count of all denied |
|---|---|---|---|
| 1. Before | 128.7 ms | 24,308 | 115.0 ms |
| 2. Role checked once per query | 69.2 ms | 14,288 | 86.2 ms |
| 3. Index added | 0.29 ms | 25 | 31.6 ms |

## 1. Before

```text
Limit (actual time=111.501..111.504 rows=20.00 loops=1)
  Buffers: shared hit=11883 read=12425
  ->  Sort (actual time=108.876..108.877 rows=20.00 loops=1)
        Sort Key: "OccurredAt" DESC, "Id" DESC
        Sort Method: top-N heapsort  Memory: 27kB
        ->  Seq Scan on "AuditEvents" (actual time=21.632..108.035 rows=5000.00 loops=1)
              Filter: ((("Outcome")::text = 'Denied'::text) AND app_user_has_role('Admin'::text))
              Rows Removed by Filter: 495000
Execution Time: 128.678 ms
```

The plans here are shortened. Read from the inside out. `Seq Scan` reads the whole table and throws away 495,000 rows. The filter also contains `app_user_has_role('Admin')`, which comes from the row-level security rule. It runs a small query for each of the 5,000 rows that are left.

## 2. The rule is evaluated once

```sql
-- before
USING (app_user_has_role('Admin'))
-- after
USING ((SELECT app_user_has_role('Admin')))
```

```text
Limit (actual time=69.185..69.192 rows=20.00 loops=1)
  InitPlan 1
    ->  Result (actual time=0.090..0.090 rows=1.00 loops=1)
  ->  Sort (actual time=69.183..69.186 rows=20.00 loops=1)
        ->  Seq Scan on "AuditEvents" (actual time=18.618..68.417 rows=5000.00 loops=1)
              Filter: ((InitPlan 1).col1 AND (("Outcome")::text = 'Denied'::text))
              Rows Removed by Filter: 495000
Execution Time: 69.218 ms
```

The subquery does not depend on the row, so PostgreSQL runs it once, as `InitPlan 1`, and reuses the answer. All rules in this project are written this way.

## 3. An index in the right order

```sql
CREATE INDEX ON "AuditEvents" ("Outcome", "OccurredAt", "Id")
```

```text
Limit (actual time=0.102..0.256 rows=20.00 loops=1)
  Buffers: shared hit=2 read=23
  ->  Index Scan Backward using "IX_AuditEvents_Outcome_OccurredAt_Id" on "AuditEvents" (actual time=0.100..0.250 rows=20.00 loops=1)
        Index Cond: (("Outcome")::text = 'Denied'::text)
        Filter: (InitPlan 1).col1
Execution Time: 0.292 ms
```

First the column compared with `=`, then the columns of the `ORDER BY`. All denied events sit next to each other in the index, already sorted. PostgreSQL walks backwards, takes 20 and stops. There is no sort step any more.

## What it costs

- Every insert also has to update the index, and the index takes disk space.
- The count for the page numbers still visits all 5,000 denied events. It grows with the number of denied events. The usual next step is to drop exact totals and page with "older than this one".
- The filtered index does not help the unfiltered list. That one has its own index on `("OccurredAt", "Id")`: 168 ms without, 0.14 ms with.
