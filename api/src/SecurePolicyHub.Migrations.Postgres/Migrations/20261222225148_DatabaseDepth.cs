using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SecurePolicyHub.Migrations.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class DatabaseDepth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AuditEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SubjectType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Details = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditEvents", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_OccurredAt_Id",
                table: "AuditEvents",
                columns: new[] { "OccurredAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_Outcome_OccurredAt_Id",
                table: "AuditEvents",
                columns: new[] { "Outcome", "OccurredAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_UserId_OccurredAt",
                table: "AuditEvents",
                columns: new[] { "UserId", "OccurredAt" });

            migrationBuilder.Sql("""
                -- Who is asking. RowSecurityInterceptor.cs sets app.user_id on every connection.
                CREATE FUNCTION app_user_id() RETURNS uuid LANGUAGE sql STABLE
                AS $$ SELECT nullif(current_setting('app.user_id', true), '')::uuid $$;

                -- Reads the role as it is now, while the access token may be up to ten minutes old.
                CREATE FUNCTION app_user_has_role(wanted text) RETURNS boolean LANGUAGE sql STABLE
                AS $$
                    SELECT EXISTS (
                        SELECT 1 FROM "UserRoles" ur JOIN "Roles" r ON r."Id" = ur."RoleId"
                        WHERE ur."UserId" = app_user_id() AND r."Name" = wanted)
                $$;

                -- SECURITY DEFINER: runs as the owner and so skips row security. Without it, the policies
                -- of Claims and ClaimApprovals would each need the other one first.
                CREATE FUNCTION claim_has_decision(claim uuid) RETURNS boolean
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public, pg_temp
                AS $$ SELECT EXISTS (SELECT 1 FROM "ClaimApprovals" WHERE "ClaimId" = claim) $$;

                -- Also as the owner, so an administrator gets totals without access to single claims.
                CREATE FUNCTION claims_summary(from_day date, to_day date)
                RETURNS TABLE (
                    "PolicyType" text, "Claims" integer, "Undecided" integer, "Approved" integer, "Rejected" integer,
                    "ClaimedAmount" numeric, "ApprovedAmount" numeric, "AverageHoursToDecision" numeric)
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public, pg_temp
                AS $$
                    SELECT p."Type"::text,
                        count(*)::integer,
                        count(*) FILTER (WHERE c."Status" IN ('Submitted', 'UnderReview'))::integer,
                        count(*) FILTER (WHERE c."Status" IN ('Approved', 'Paid'))::integer,
                        count(*) FILTER (WHERE c."Status" = 'Rejected')::integer,
                        sum(c."Amount"),
                        coalesce(sum(c."Amount") FILTER (WHERE c."Status" IN ('Approved', 'Paid')), 0),
                        round((avg(extract(epoch FROM last."DecidedAt" - c."SubmittedAt") / 3600)
                            FILTER (WHERE c."Status" IN ('Approved', 'Paid', 'Rejected')))::numeric, 1)
                    FROM "Claims" c
                    JOIN "Policies" p ON p."Id" = c."PolicyId"
                    LEFT JOIN LATERAL (
                        SELECT max(a."DecidedAt") AS "DecidedAt" FROM "ClaimApprovals" a WHERE a."ClaimId" = c."Id") last ON true
                    WHERE app_user_has_role('Admin')
                        AND c."SubmittedAt" >= from_day::timestamp AT TIME ZONE 'UTC'
                        AND c."SubmittedAt" < (to_day + 1)::timestamp AT TIME ZONE 'UTC'
                    GROUP BY p."Type"
                    ORDER BY p."Type"
                $$;

                REVOKE ALL ON FUNCTION app_user_id(), app_user_has_role(text), claim_has_decision(uuid), claims_summary(date, date)
                    FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION app_user_id(), app_user_has_role(text), claim_has_decision(uuid), claims_summary(date, date)
                    TO policyhub_app;

                -- Append-only: nobody can change or delete an event through the API's connection.
                GRANT SELECT, INSERT ON "AuditEvents" TO policyhub_app;
                """);

            // (SELECT f()) is evaluated once per query, f() alone once per row. See docs/query-tuning.md.
            migrationBuilder.Sql("""
                ALTER TABLE "Customers" ENABLE ROW LEVEL SECURITY;
                CREATE POLICY read_customers ON "Customers" FOR SELECT USING (
                    "UserId" = (SELECT app_user_id())
                    OR "AgentId" = (SELECT app_user_id())
                    OR (SELECT app_user_has_role('Admin'))
                    OR (SELECT app_user_has_role('Adjuster')));
                -- Registration happens before anyone is signed in.
                CREATE POLICY add_customers ON "Customers" FOR INSERT WITH CHECK ("AgentId" IS NULL);
                CREATE POLICY assign_agents ON "Customers" FOR UPDATE USING ((SELECT app_user_has_role('Admin')));

                ALTER TABLE "Claims" ENABLE ROW LEVEL SECURITY;
                CREATE POLICY read_own_claims ON "Claims" FOR SELECT USING (EXISTS (
                    SELECT 1 FROM "Customers" c WHERE c."Id" = "Claims"."CustomerId" AND c."UserId" = (SELECT app_user_id())));
                CREATE POLICY file_claims ON "Claims" FOR INSERT WITH CHECK ("Status" = 'Submitted' AND "AdjusterId" IS NULL AND EXISTS (
                    SELECT 1 FROM "Customers" c WHERE c."Id" = "Claims"."CustomerId" AND c."UserId" = (SELECT app_user_id())));
                -- Adding a document raises the claim's version. The trigger below allows nothing else.
                CREATE POLICY add_to_own_claims ON "Claims" FOR UPDATE USING ("Status" IN ('Submitted', 'UnderReview') AND EXISTS (
                    SELECT 1 FROM "Customers" c WHERE c."Id" = "Claims"."CustomerId" AND c."UserId" = (SELECT app_user_id())));
                -- Slightly wider than the rule in ClaimService.VisibleTo: any claim with a decision, not only open ones.
                -- The row must still be visible after the change that closes it.
                CREATE POLICY claims_to_review ON "Claims" FOR SELECT USING (
                    (SELECT app_user_has_role('Adjuster'))
                    AND ("Status" = 'Submitted' OR "AdjusterId" = (SELECT app_user_id()) OR claim_has_decision("Id")));
                CREATE POLICY review_claims ON "Claims" FOR UPDATE USING (
                    (SELECT app_user_has_role('Adjuster'))
                    AND ("Status" = 'Submitted' OR "AdjusterId" = (SELECT app_user_id()) OR claim_has_decision("Id")));

                ALTER TABLE "Policies" ENABLE ROW LEVEL SECURITY;
                CREATE POLICY own_policies ON "Policies" FOR SELECT USING ("Status" <> 'Draft' AND EXISTS (
                    SELECT 1 FROM "Customers" c WHERE c."Id" = "Policies"."CustomerId" AND c."UserId" = (SELECT app_user_id())));
                -- Filing a claim raises ClaimedAmount.
                CREATE POLICY claim_on_own_policies ON "Policies" FOR UPDATE USING ("Status" <> 'Draft' AND EXISTS (
                    SELECT 1 FROM "Customers" c WHERE c."Id" = "Policies"."CustomerId" AND c."UserId" = (SELECT app_user_id())));
                CREATE POLICY policies_of_my_customers ON "Policies" USING ((SELECT app_user_has_role('Agent')) AND EXISTS (
                    SELECT 1 FROM "Customers" c WHERE c."Id" = "Policies"."CustomerId" AND c."AgentId" = (SELECT app_user_id())));
                CREATE POLICY policies_with_claims ON "Policies" FOR SELECT USING ((SELECT app_user_has_role('Adjuster')) AND EXISTS (
                    SELECT 1 FROM "Claims" c WHERE c."PolicyId" = "Policies"."Id"));
                -- Rejecting a claim lowers ClaimedAmount.
                CREATE POLICY release_coverage ON "Policies" FOR UPDATE USING ((SELECT app_user_has_role('Adjuster')) AND EXISTS (
                    SELECT 1 FROM "Claims" c WHERE c."PolicyId" = "Policies"."Id"));

                -- The subqueries on Claims obey the policies of Claims.
                ALTER TABLE "ClaimApprovals" ENABLE ROW LEVEL SECURITY;
                CREATE POLICY read_decisions ON "ClaimApprovals" FOR SELECT USING (EXISTS (
                    SELECT 1 FROM "Claims" c WHERE c."Id" = "ClaimApprovals"."ClaimId"));
                CREATE POLICY add_own_decision ON "ClaimApprovals" FOR INSERT WITH CHECK (
                    "AdjusterId" = (SELECT app_user_id())
                    AND (SELECT app_user_has_role('Adjuster'))
                    AND EXISTS (
                        SELECT 1 FROM "Claims" c JOIN "Customers" owner ON owner."Id" = c."CustomerId"
                        WHERE c."Id" = "ClaimApprovals"."ClaimId" AND owner."UserId" <> (SELECT app_user_id())));

                ALTER TABLE "ClaimDocuments" ENABLE ROW LEVEL SECURITY;
                CREATE POLICY read_documents ON "ClaimDocuments" FOR SELECT USING (EXISTS (
                    SELECT 1 FROM "Claims" c WHERE c."Id" = "ClaimDocuments"."ClaimId"));
                CREATE POLICY add_documents ON "ClaimDocuments" FOR INSERT WITH CHECK (EXISTS (
                    SELECT 1 FROM "Claims" c JOIN "Customers" owner ON owner."Id" = c."CustomerId"
                    WHERE c."Id" = "ClaimDocuments"."ClaimId" AND owner."UserId" = (SELECT app_user_id())));

                -- Row security decides which rows may change, but not which columns. These triggers do.
                -- The owner of the tables is not limited, as with row security.
                CREATE FUNCTION limit_claim_changes() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    allowed text[] := CASE WHEN app_user_has_role('Adjuster')
                        THEN ARRAY['Status', 'AdjusterId', 'PaidAt', 'Version'] ELSE ARRAY['Version'] END;
                BEGIN
                    IF row_security_active(TG_RELID) AND to_jsonb(NEW) - allowed <> to_jsonb(OLD) - allowed THEN
                        RAISE insufficient_privilege USING MESSAGE = 'This user may not change these columns of a claim.';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER limit_changes BEFORE UPDATE ON "Claims" FOR EACH ROW EXECUTE FUNCTION limit_claim_changes();

                CREATE FUNCTION limit_policy_changes() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    allowed text[] := CASE WHEN app_user_has_role('Agent')
                        THEN ARRAY['Type', 'Status', 'Premium', 'CoverageLimit', 'StartDate', 'EndDate', 'Version']
                        ELSE ARRAY['ClaimedAmount'] END;
                BEGIN
                    IF row_security_active(TG_RELID) AND to_jsonb(NEW) - allowed <> to_jsonb(OLD) - allowed THEN
                        RAISE insufficient_privilege USING MESSAGE = 'This user may not change these columns of a policy.';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER limit_changes BEFORE UPDATE ON "Policies" FOR EACH ROW EXECUTE FUNCTION limit_policy_changes();

                ALTER TABLE "AuditEvents" ENABLE ROW LEVEL SECURITY;
                CREATE POLICY admins_read ON "AuditEvents" FOR SELECT USING ((SELECT app_user_has_role('Admin')));
                CREATE POLICY only_in_own_name ON "AuditEvents" FOR INSERT WITH CHECK (
                    "UserId" IS NOT DISTINCT FROM (SELECT app_user_id()));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // CASCADE also drops the row security policies that use the functions.
            migrationBuilder.Sql("""
                DROP FUNCTION limit_claim_changes(), limit_policy_changes() CASCADE;
                DROP FUNCTION claims_summary(date, date), claim_has_decision(uuid), app_user_has_role(text), app_user_id() CASCADE;
                DROP POLICY add_customers ON "Customers";
                DROP POLICY read_decisions ON "ClaimApprovals";
                DROP POLICY read_documents ON "ClaimDocuments";
                ALTER TABLE "Customers" DISABLE ROW LEVEL SECURITY;
                ALTER TABLE "Policies" DISABLE ROW LEVEL SECURITY;
                ALTER TABLE "Claims" DISABLE ROW LEVEL SECURITY;
                ALTER TABLE "ClaimApprovals" DISABLE ROW LEVEL SECURITY;
                ALTER TABLE "ClaimDocuments" DISABLE ROW LEVEL SECURITY;
                """);

            migrationBuilder.DropTable(
                name: "AuditEvents");
        }
    }
}
