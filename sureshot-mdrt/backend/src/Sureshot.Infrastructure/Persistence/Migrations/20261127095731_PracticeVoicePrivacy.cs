using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sureshot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PracticeVoicePrivacy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "privacy_requests",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    details = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_note = table.Column<string>(type: "text", nullable: true),
                    download_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    downloads = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_privacy_requests", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "role_play_sessions",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    persona = table.Column<string>(type: "text", nullable: false),
                    locale = table.Column<string>(type: "text", nullable: false),
                    scenario = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    turns = table.Column<string>(type: "jsonb", nullable: false),
                    scores = table.Column<string>(type: "jsonb", nullable: false),
                    overall = table.Column<int>(type: "integer", nullable: true),
                    strengths = table.Column<string>(type: "jsonb", nullable: false),
                    improvements = table.Column<string>(type: "jsonb", nullable: false),
                    ethics_flags = table.Column<string>(type: "jsonb", nullable: false),
                    engine = table.Column<string>(type: "text", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_role_play_sessions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "voice_reports",
                schema: "daily",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enrolment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    locale = table.Column<string>(type: "text", nullable: false),
                    consent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    audio_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    transcript_source = table.Column<string>(type: "text", nullable: false),
                    transcript = table.Column<string>(type: "text", nullable: false),
                    extracted = table.Column<string>(type: "jsonb", nullable: false),
                    extracted_note = table.Column<string>(type: "text", nullable: true),
                    engine = table.Column<string>(type: "text", nullable: false),
                    confirmed = table.Column<string>(type: "jsonb", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_voice_reports", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_privacy_requests_status_due_at",
                schema: "core",
                table: "privacy_requests",
                columns: new[] { "status", "due_at" });

            migrationBuilder.CreateIndex(
                name: "ix_privacy_requests_user_id",
                schema: "core",
                table: "privacy_requests",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_role_play_sessions_user_id_started_at",
                schema: "learning",
                table: "role_play_sessions",
                columns: new[] { "user_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_voice_reports_user_id_date",
                schema: "daily",
                table: "voice_reports",
                columns: new[] { "user_id", "date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "privacy_requests",
                schema: "core");

            migrationBuilder.DropTable(
                name: "role_play_sessions",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "voice_reports",
                schema: "daily");
        }
    }
}
