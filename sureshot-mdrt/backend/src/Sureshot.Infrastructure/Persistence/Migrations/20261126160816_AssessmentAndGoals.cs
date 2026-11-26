using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sureshot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssessmentAndGoals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "assessment");

            migrationBuilder.EnsureSchema(
                name: "goals");

            migrationBuilder.CreateTable(
                name: "assignments",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cohort_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_code = table.Column<string>(type: "text", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_assignments", x => x.id);
                    table.ForeignKey(
                        name: "fk_assignments_cohorts_cohort_id",
                        column: x => x.cohort_id,
                        principalSchema: "programme",
                        principalTable: "cohorts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "coaching_rules",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dimension = table.Column<string>(type: "text", nullable: false),
                    below_score = table.Column<decimal>(type: "numeric", nullable: false),
                    recommendation = table.Column<string>(type: "text", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_coaching_rules", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "drafts",
                schema: "goals",
                columns: table => new
                {
                    enrolment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    values = table.Column<string>(type: "jsonb", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_drafts", x => x.enrolment_id);
                    table.ForeignKey(
                        name: "fk_drafts_enrolments_enrolment_id",
                        column: x => x.enrolment_id,
                        principalSchema: "programme",
                        principalTable: "enrolments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "goal_versions",
                schema: "goals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    enrolment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_number = table.Column<int>(type: "integer", nullable: false),
                    locked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    submitted_by = table.Column<Guid>(type: "uuid", nullable: false),
                    declaration_text = table.Column<string>(type: "text", nullable: false),
                    reset_request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    values = table.Column<string>(type: "jsonb", nullable: false),
                    monthly_breakdown = table.Column<string>(type: "jsonb", nullable: false),
                    planner_snapshot_json = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goal_versions", x => x.id);
                    table.ForeignKey(
                        name: "fk_goal_versions_enrolments_enrolment_id",
                        column: x => x.enrolment_id,
                        principalSchema: "programme",
                        principalTable: "enrolments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "metric_definitions",
                schema: "goals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cohort_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    name_i18n = table.Column<string>(type: "jsonb", nullable: false),
                    unit = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    period = table.Column<int>(type: "integer", nullable: false),
                    definition = table.Column<string>(type: "text", nullable: false),
                    required = table.Column<bool>(type: "boolean", nullable: false),
                    min = table.Column<decimal>(type: "numeric", nullable: false),
                    max = table.Column<decimal>(type: "numeric", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_metric_definitions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "reset_requests",
                schema: "goals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    enrolment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    current_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    proposed = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_note = table.Column<string>(type: "text", nullable: true),
                    new_version_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reset_requests", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "skill_profiles",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scores = table.Column<string>(type: "jsonb", nullable: false),
                    strengths = table.Column<string>(type: "jsonb", nullable: false),
                    development_areas = table.Column<string>(type: "jsonb", nullable: false),
                    recommendations = table.Column<string>(type: "jsonb", nullable: false),
                    baseline = table.Column<string>(type: "jsonb", nullable: false),
                    rubric_version = table.Column<string>(type: "text", nullable: false),
                    generated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_skill_profiles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "templates",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    copied_from_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_templates", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "goal_current",
                schema: "goals",
                columns: table => new
                {
                    enrolment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    goal_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goal_current", x => x.enrolment_id);
                    table.ForeignKey(
                        name: "fk_goal_current_goal_versions_goal_version_id",
                        column: x => x.goal_version_id,
                        principalSchema: "goals",
                        principalTable: "goal_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attempts",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_question_code = table.Column<string>(type: "text", nullable: true),
                    reopened_from_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reopen_reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attempts", x => x.id);
                    table.ForeignKey(
                        name: "fk_attempts_assignments_assignment_id",
                        column: x => x.assignment_id,
                        principalSchema: "assessment",
                        principalTable: "assignments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_attempts_templates_template_id",
                        column: x => x.template_id,
                        principalSchema: "assessment",
                        principalTable: "templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_attempts_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "core",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sections",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    title_i18n = table.Column<string>(type: "jsonb", nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    all_optional = table.Column<bool>(type: "boolean", nullable: false),
                    restricted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sections", x => x.id);
                    table.ForeignKey(
                        name: "fk_sections_templates_template_id",
                        column: x => x.template_id,
                        principalSchema: "assessment",
                        principalTable: "templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "answers",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    question_code = table.Column<string>(type: "text", nullable: false),
                    value_json = table.Column<string>(type: "jsonb", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_answers", x => x.id);
                    table.ForeignKey(
                        name: "fk_answers_attempts_attempt_id",
                        column: x => x.attempt_id,
                        principalSchema: "assessment",
                        principalTable: "attempts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "questions",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    section_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    order = table.Column<int>(type: "integer", nullable: false),
                    type = table.Column<int>(type: "integer", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    text_i18n = table.Column<string>(type: "jsonb", nullable: false),
                    why_we_ask = table.Column<string>(type: "text", nullable: true),
                    required = table.Column<bool>(type: "boolean", nullable: false),
                    sensitive = table.Column<bool>(type: "boolean", nullable: false),
                    condition = table.Column<string>(type: "jsonb", nullable: true),
                    correct_answer = table.Column<string>(type: "text", nullable: true),
                    dimension = table.Column<string>(type: "text", nullable: false),
                    reverse_scored = table.Column<bool>(type: "boolean", nullable: false),
                    min = table.Column<decimal>(type: "numeric", nullable: true),
                    max = table.Column<decimal>(type: "numeric", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_questions", x => x.id);
                    table.ForeignKey(
                        name: "fk_questions_sections_section_id",
                        column: x => x.section_id,
                        principalSchema: "assessment",
                        principalTable: "sections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_questions_templates_template_id",
                        column: x => x.template_id,
                        principalSchema: "assessment",
                        principalTable: "templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "question_options",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order = table.Column<int>(type: "integer", nullable: false),
                    value = table.Column<string>(type: "text", nullable: false),
                    label_i18n = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_question_options", x => x.id);
                    table.ForeignKey(
                        name: "fk_question_options_questions_question_id",
                        column: x => x.question_id,
                        principalSchema: "assessment",
                        principalTable: "questions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_answers_attempt_id_question_id",
                schema: "assessment",
                table: "answers",
                columns: new[] { "attempt_id", "question_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_assignments_cohort_id_template_code",
                schema: "assessment",
                table: "assignments",
                columns: new[] { "cohort_id", "template_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_attempts_assignment_id",
                schema: "assessment",
                table: "attempts",
                column: "assignment_id");

            migrationBuilder.CreateIndex(
                name: "ix_attempts_template_id",
                schema: "assessment",
                table: "attempts",
                column: "template_id");

            migrationBuilder.CreateIndex(
                name: "ux_attempts_one_live",
                schema: "assessment",
                table: "attempts",
                columns: new[] { "user_id", "assignment_id" },
                unique: true,
                filter: "status <> 2");

            migrationBuilder.CreateIndex(
                name: "ix_goal_current_goal_version_id",
                schema: "goals",
                table: "goal_current",
                column: "goal_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_goal_versions_enrolment_id_version_number",
                schema: "goals",
                table: "goal_versions",
                columns: new[] { "enrolment_id", "version_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_metric_definitions_cohort_id_code",
                schema: "goals",
                table: "metric_definitions",
                columns: new[] { "cohort_id", "code" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_question_options_question_id",
                schema: "assessment",
                table: "question_options",
                column: "question_id");

            migrationBuilder.CreateIndex(
                name: "ix_questions_section_id",
                schema: "assessment",
                table: "questions",
                column: "section_id");

            migrationBuilder.CreateIndex(
                name: "ix_questions_template_id_code",
                schema: "assessment",
                table: "questions",
                columns: new[] { "template_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_reset_one_pending",
                schema: "goals",
                table: "reset_requests",
                column: "enrolment_id",
                unique: true,
                filter: "status = 0");

            migrationBuilder.CreateIndex(
                name: "ix_sections_template_id_number",
                schema: "assessment",
                table: "sections",
                columns: new[] { "template_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_skill_profiles_attempt_id",
                schema: "assessment",
                table: "skill_profiles",
                column: "attempt_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_skill_profiles_user_id",
                schema: "assessment",
                table: "skill_profiles",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_templates_code_version",
                schema: "assessment",
                table: "templates",
                columns: new[] { "code", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_templates_one_draft",
                schema: "assessment",
                table: "templates",
                column: "code",
                unique: true,
                filter: "status = 0");
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION goals.reject_change() RETURNS trigger AS $$
BEGIN
  RAISE EXCEPTION 'goals.goal_versions is insert-only: locked goals cannot be changed';
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER trg_goal_versions_insert_only
  BEFORE UPDATE OR DELETE ON goals.goal_versions
  FOR EACH ROW EXECUTE FUNCTION goals.reject_change();
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_goal_versions_insert_only ON goals.goal_versions; DROP FUNCTION IF EXISTS goals.reject_change();");
            migrationBuilder.DropTable(
                name: "answers",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "coaching_rules",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "drafts",
                schema: "goals");

            migrationBuilder.DropTable(
                name: "goal_current",
                schema: "goals");

            migrationBuilder.DropTable(
                name: "metric_definitions",
                schema: "goals");

            migrationBuilder.DropTable(
                name: "question_options",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "reset_requests",
                schema: "goals");

            migrationBuilder.DropTable(
                name: "skill_profiles",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "attempts",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "goal_versions",
                schema: "goals");

            migrationBuilder.DropTable(
                name: "questions",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "assignments",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "sections",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "templates",
                schema: "assessment");
        }
    }
}
