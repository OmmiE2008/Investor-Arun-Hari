using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sureshot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Governance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "governance");

            migrationBuilder.AddColumn<decimal>(
                name: "cap_per_agent",
                schema: "performance",
                table: "competitions",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "group_ids",
                schema: "performance",
                table: "competitions",
                type: "jsonb",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "mode",
                schema: "performance",
                table: "competitions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "period",
                schema: "performance",
                table: "competitions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "points_per_unit",
                schema: "performance",
                table: "competitions",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "rules",
                schema: "performance",
                table: "competitions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "rules_version",
                schema: "performance",
                table: "competitions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "tie_break",
                schema: "performance",
                table: "competitions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "achievements",
                schema: "governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    name_i18n = table.Column<string>(type: "jsonb", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    criterion = table.Column<int>(type: "integer", nullable: false),
                    threshold = table.Column<decimal>(type: "numeric", nullable: false),
                    icon = table.Column<string>(type: "text", nullable: false),
                    propose_reward = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_achievements", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "agent_achievements",
                schema: "governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    achievement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    earned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    evidence = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_achievements", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "case_events",
                schema: "governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from = table.Column<int>(type: "integer", nullable: true),
                    to = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_events", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "case_evidence",
                schema: "governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    added_by = table.Column<Guid>(type: "uuid", nullable: false),
                    party = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    data_json = table.Column<string>(type: "jsonb", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_evidence", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "competition_corrections",
                schema: "performance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    agent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    points_adjustment = table.Column<decimal>(type: "numeric", nullable: false),
                    disqualified = table.Column<bool>(type: "boolean", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    by = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_competition_corrections", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "group_messages",
                schema: "community",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    moderated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    moderation_note = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_group_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "groups",
                schema: "programme",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cohort_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    rule_locale = table.Column<string>(type: "text", nullable: true),
                    rule_min_years = table.Column<int>(type: "integer", nullable: true),
                    rule_max_years = table.Column<int>(type: "integer", nullable: true),
                    rule_region = table.Column<string>(type: "text", nullable: true),
                    has_room = table.Column<bool>(type: "boolean", nullable: false),
                    pinned_message = table.Column<string>(type: "text", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_groups", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "leaderboard_snapshots",
                schema: "performance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "text", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_by = table.Column<Guid>(type: "uuid", nullable: false),
                    rows_json = table.Column<string>(type: "jsonb", nullable: false),
                    is_final = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_leaderboard_snapshots", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "policies",
                schema: "governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    trigger = table.Column<string>(type: "text", nullable: false),
                    evidence_required = table.Column<string>(type: "text", nullable: false),
                    consequence = table.Column<int>(type: "integer", nullable: false),
                    actions = table.Column<string>(type: "jsonb", nullable: false),
                    amount = table.Column<decimal>(type: "numeric", nullable: true),
                    amount_formula = table.Column<string>(type: "text", nullable: true),
                    max_liability = table.Column<decimal>(type: "numeric", nullable: true),
                    notice_period_days = table.Column<int>(type: "integer", nullable: false),
                    response_window_days = table.Column<int>(type: "integer", nullable: false),
                    appeal_window_days = table.Column<int>(type: "integer", nullable: false),
                    appeal_process = table.Column<string>(type: "text", nullable: false),
                    final_authority = table.Column<string>(type: "text", nullable: false),
                    legally_reviewed = table.Column<bool>(type: "boolean", nullable: false),
                    legal_review_note = table.Column<string>(type: "text", nullable: true),
                    legal_review_recorded_by = table.Column<Guid>(type: "uuid", nullable: true),
                    legal_review_recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_policies", x => x.id);
                    table.CheckConstraint("ck_policy_money", "consequence = 0 OR (max_liability > 0 AND (amount IS NULL OR amount <= max_liability))");
                });

            migrationBuilder.CreateTable(
                name: "rewards",
                schema: "governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    agent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    value = table.Column<decimal>(type: "numeric", nullable: true),
                    evidence = table.Column<string>(type: "text", nullable: true),
                    source_key = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    proposed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    proposed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_note = table.Column<string>(type: "text", nullable: true),
                    fulfilled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fulfilment_note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rewards", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "group_members",
                schema: "programme",
                columns: table => new
                {
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_moderator = table.Column<bool>(type: "boolean", nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_group_members", x => new { x.group_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_group_members_groups_group_id",
                        column: x => x.group_id,
                        principalSchema: "programme",
                        principalTable: "groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cases",
                schema: "governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    agent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    policy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    policy_version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    summary = table.Column<string>(type: "text", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    raised_by = table.Column<Guid>(type: "uuid", nullable: false),
                    raised_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reviewer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    notice_text = table.Column<string>(type: "text", nullable: true),
                    notice_issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    response_due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    agent_response = table.Column<string>(type: "text", nullable: true),
                    responded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    appeal_text = table.Column<string>(type: "text", nullable: true),
                    appealed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    appeal_due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    proposed_action = table.Column<string>(type: "text", nullable: true),
                    proposed_amount = table.Column<decimal>(type: "numeric", nullable: true),
                    final_amount = table.Column<decimal>(type: "numeric", nullable: true),
                    final_action = table.Column<string>(type: "text", nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_reason = table.Column<string>(type: "text", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cases", x => x.id);
                    table.CheckConstraint("ck_case_final_amount", "final_amount IS NULL OR decided_by IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_cases_policies_policy_id",
                        column: x => x.policy_id,
                        principalSchema: "governance",
                        principalTable: "policies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cases_users_agent_id",
                        column: x => x.agent_id,
                        principalSchema: "core",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reward_ledger",
                schema: "governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    agent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reward_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric", nullable: false),
                    currency = table.Column<string>(type: "text", nullable: false),
                    reference = table.Column<string>(type: "text", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    posted_by = table.Column<Guid>(type: "uuid", nullable: false),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reward_ledger", x => x.id);
                    table.ForeignKey(
                        name: "fk_reward_ledger_rewards_reward_id",
                        column: x => x.reward_id,
                        principalSchema: "governance",
                        principalTable: "rewards",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "penalty_ledger",
                schema: "governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    agent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: true),
                    type = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric", nullable: false),
                    currency = table.Column<string>(type: "text", nullable: false),
                    reference = table.Column<string>(type: "text", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    reverses_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    posted_by = table.Column<Guid>(type: "uuid", nullable: false),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_penalty_ledger", x => x.id);
                    table.ForeignKey(
                        name: "fk_penalty_ledger_cases_case_id",
                        column: x => x.case_id,
                        principalSchema: "governance",
                        principalTable: "cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_achievements_code",
                schema: "governance",
                table: "achievements",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_agent_achievements_user_id_achievement_id",
                schema: "governance",
                table: "agent_achievements",
                columns: new[] { "user_id", "achievement_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_case_events_case_id_at",
                schema: "governance",
                table: "case_events",
                columns: new[] { "case_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_case_evidence_case_id",
                schema: "governance",
                table: "case_evidence",
                column: "case_id");

            migrationBuilder.CreateIndex(
                name: "ix_cases_agent_id_status",
                schema: "governance",
                table: "cases",
                columns: new[] { "agent_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_cases_number",
                schema: "governance",
                table: "cases",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cases_policy_id",
                schema: "governance",
                table: "cases",
                column: "policy_id");

            migrationBuilder.CreateIndex(
                name: "ix_competition_corrections_competition_id_agent_id",
                schema: "performance",
                table: "competition_corrections",
                columns: new[] { "competition_id", "agent_id" });

            migrationBuilder.CreateIndex(
                name: "ix_group_members_user_id",
                schema: "programme",
                table: "group_members",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_group_messages_group_id_status_created_at",
                schema: "community",
                table: "group_messages",
                columns: new[] { "group_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_groups_cohort_id_name",
                schema: "programme",
                table: "groups",
                columns: new[] { "cohort_id", "name" });

            migrationBuilder.CreateIndex(
                name: "ix_leaderboard_snapshots_competition_id_published_at",
                schema: "performance",
                table: "leaderboard_snapshots",
                columns: new[] { "competition_id", "published_at" });

            migrationBuilder.CreateIndex(
                name: "ix_penalty_ledger_agent_id",
                schema: "governance",
                table: "penalty_ledger",
                column: "agent_id");

            migrationBuilder.CreateIndex(
                name: "ix_penalty_ledger_case_id",
                schema: "governance",
                table: "penalty_ledger",
                column: "case_id");

            migrationBuilder.CreateIndex(
                name: "ix_penalty_ledger_reverses_entry_id",
                schema: "governance",
                table: "penalty_ledger",
                column: "reverses_entry_id",
                unique: true,
                filter: "reverses_entry_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_policies_code_version",
                schema: "governance",
                table: "policies",
                columns: new[] { "code", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reward_ledger_agent_id",
                schema: "governance",
                table: "reward_ledger",
                column: "agent_id");

            migrationBuilder.CreateIndex(
                name: "ix_reward_ledger_reward_id",
                schema: "governance",
                table: "reward_ledger",
                column: "reward_id");

            migrationBuilder.CreateIndex(
                name: "ix_rewards_agent_id_status",
                schema: "governance",
                table: "rewards",
                columns: new[] { "agent_id", "status" });
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION governance.reject_change() RETURNS trigger AS $$
BEGIN
  RAISE EXCEPTION '% is append-only: post a reversal or adjustment instead', TG_TABLE_NAME;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER trg_penalty_ledger_append_only BEFORE UPDATE OR DELETE ON governance.penalty_ledger FOR EACH ROW EXECUTE FUNCTION governance.reject_change();
CREATE TRIGGER trg_penalty_ledger_no_truncate BEFORE TRUNCATE ON governance.penalty_ledger FOR EACH STATEMENT EXECUTE FUNCTION governance.reject_change();
CREATE TRIGGER trg_reward_ledger_append_only BEFORE UPDATE OR DELETE ON governance.reward_ledger FOR EACH ROW EXECUTE FUNCTION governance.reject_change();
CREATE TRIGGER trg_reward_ledger_no_truncate BEFORE TRUNCATE ON governance.reward_ledger FOR EACH STATEMENT EXECUTE FUNCTION governance.reject_change();
CREATE TRIGGER trg_case_events_append_only BEFORE UPDATE OR DELETE ON governance.case_events FOR EACH ROW EXECUTE FUNCTION governance.reject_change();
CREATE TRIGGER trg_case_evidence_append_only BEFORE UPDATE OR DELETE ON governance.case_evidence FOR EACH ROW EXECUTE FUNCTION governance.reject_change();
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS trg_penalty_ledger_append_only ON governance.penalty_ledger;
DROP TRIGGER IF EXISTS trg_penalty_ledger_no_truncate ON governance.penalty_ledger;
DROP TRIGGER IF EXISTS trg_reward_ledger_append_only ON governance.reward_ledger;
DROP TRIGGER IF EXISTS trg_reward_ledger_no_truncate ON governance.reward_ledger;
DROP TRIGGER IF EXISTS trg_case_events_append_only ON governance.case_events;
DROP TRIGGER IF EXISTS trg_case_evidence_append_only ON governance.case_evidence;
DROP FUNCTION IF EXISTS governance.reject_change();");
            migrationBuilder.DropTable(
                name: "achievements",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "agent_achievements",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "case_events",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "case_evidence",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "competition_corrections",
                schema: "performance");

            migrationBuilder.DropTable(
                name: "group_members",
                schema: "programme");

            migrationBuilder.DropTable(
                name: "group_messages",
                schema: "community");

            migrationBuilder.DropTable(
                name: "leaderboard_snapshots",
                schema: "performance");

            migrationBuilder.DropTable(
                name: "penalty_ledger",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "reward_ledger",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "groups",
                schema: "programme");

            migrationBuilder.DropTable(
                name: "cases",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "rewards",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "policies",
                schema: "governance");

            migrationBuilder.DropColumn(
                name: "cap_per_agent",
                schema: "performance",
                table: "competitions");

            migrationBuilder.DropColumn(
                name: "group_ids",
                schema: "performance",
                table: "competitions");

            migrationBuilder.DropColumn(
                name: "mode",
                schema: "performance",
                table: "competitions");

            migrationBuilder.DropColumn(
                name: "period",
                schema: "performance",
                table: "competitions");

            migrationBuilder.DropColumn(
                name: "points_per_unit",
                schema: "performance",
                table: "competitions");

            migrationBuilder.DropColumn(
                name: "rules",
                schema: "performance",
                table: "competitions");

            migrationBuilder.DropColumn(
                name: "rules_version",
                schema: "performance",
                table: "competitions");

            migrationBuilder.DropColumn(
                name: "tie_break",
                schema: "performance",
                table: "competitions");
        }
    }
}
