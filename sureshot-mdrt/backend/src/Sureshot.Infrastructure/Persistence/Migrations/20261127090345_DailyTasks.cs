using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sureshot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DailyTasks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "report_corrections",
                schema: "daily",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    enrolment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    proposed = table.Column<string>(type: "jsonb", nullable: false),
                    original = table.Column<string>(type: "jsonb", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_report_corrections", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "task_definitions",
                schema: "daily",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cohort_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code = table.Column<string>(type: "text", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    title_i18n = table.Column<string>(type: "jsonb", nullable: false),
                    help = table.Column<string>(type: "text", nullable: true),
                    section = table.Column<int>(type: "integer", nullable: false),
                    type = table.Column<int>(type: "integer", nullable: false),
                    frequency = table.Column<int>(type: "integer", nullable: false),
                    days = table.Column<string>(type: "jsonb", nullable: false),
                    day_of_month = table.Column<int>(type: "integer", nullable: true),
                    activity_code = table.Column<string>(type: "text", nullable: true),
                    target = table.Column<decimal>(type: "numeric", nullable: true),
                    unit = table.Column<string>(type: "text", nullable: true),
                    weight = table.Column<decimal>(type: "numeric", nullable: false),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    due_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    max_credit_percent = table.Column<int>(type: "integer", nullable: false),
                    evidence_required = table.Column<bool>(type: "boolean", nullable: false),
                    active_from = table.Column<DateOnly>(type: "date", nullable: true),
                    active_to = table.Column<DateOnly>(type: "date", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_definitions", x => x.id);
                    table.CheckConstraint("ck_task_weight", "weight > 0");
                });

            migrationBuilder.CreateTable(
                name: "task_entries",
                schema: "daily",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    enrolment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    done = table.Column<bool>(type: "boolean", nullable: false),
                    value = table.Column<decimal>(type: "numeric", nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    evidence_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    evidence_note = table.Column<string>(type: "text", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_entries", x => x.id);
                    table.ForeignKey(
                        name: "fk_task_entries_enrolments_enrolment_id",
                        column: x => x.enrolment_id,
                        principalSchema: "programme",
                        principalTable: "enrolments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_task_entries_task_definitions_task_id",
                        column: x => x.task_id,
                        principalSchema: "daily",
                        principalTable: "task_definitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_report_corrections_enrolment_id_date",
                schema: "daily",
                table: "report_corrections",
                columns: new[] { "enrolment_id", "date" });

            migrationBuilder.CreateIndex(
                name: "ix_task_definitions_cohort_id_code",
                schema: "daily",
                table: "task_definitions",
                columns: new[] { "cohort_id", "code" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_task_entries_enrolment_id_date_task_id",
                schema: "daily",
                table: "task_entries",
                columns: new[] { "enrolment_id", "date", "task_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_task_entries_task_id",
                schema: "daily",
                table: "task_entries",
                column: "task_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "report_corrections",
                schema: "daily");

            migrationBuilder.DropTable(
                name: "task_entries",
                schema: "daily");

            migrationBuilder.DropTable(
                name: "task_definitions",
                schema: "daily");
        }
    }
}
