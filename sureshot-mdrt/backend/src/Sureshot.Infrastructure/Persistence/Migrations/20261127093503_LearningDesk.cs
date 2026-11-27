using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Sureshot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LearningDesk : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "platform");

            migrationBuilder.AddColumn<string>(
                name: "file_ids",
                schema: "learning",
                table: "query_messages",
                type: "jsonb",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "internal",
                schema: "learning",
                table: "query_messages",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "assignment_reason",
                schema: "learning",
                table: "queries",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "closed_at",
                schema: "learning",
                table: "queries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "escalated_at",
                schema: "learning",
                table: "queries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "escalation_level",
                schema: "learning",
                table: "queries",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "feedback",
                schema: "learning",
                table: "queries",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "first_responded_at",
                schema: "learning",
                table: "queries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "first_response_due_at",
                schema: "learning",
                table: "queries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "locale",
                schema: "learning",
                table: "queries",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "number",
                schema: "learning",
                table: "queries",
                type: "integer",
                nullable: false)
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

            migrationBuilder.AddColumn<int>(
                name: "priority",
                schema: "learning",
                table: "queries",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "rating",
                schema: "learning",
                table: "queries",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resolution_due_at",
                schema: "learning",
                table: "queries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resolved_at",
                schema: "learning",
                table: "queries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "comments",
                schema: "community",
                table: "posts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "file_id",
                schema: "community",
                table: "posts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "group_id",
                schema: "community",
                table: "posts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_featured",
                schema: "community",
                table: "posts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "locale",
                schema: "community",
                table: "posts",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "reports",
                schema: "community",
                table: "posts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "community",
                table: "posts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reaction",
                schema: "community",
                table: "post_cheers",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "file_id",
                schema: "learning",
                table: "lessons",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                schema: "learning",
                table: "courses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "category",
                schema: "learning",
                table: "courses",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "cohort_ids",
                schema: "learning",
                table: "courses",
                type: "jsonb",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "group_ids",
                schema: "learning",
                table: "courses",
                type: "jsonb",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "locale",
                schema: "learning",
                table: "courses",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "mandatory",
                schema: "learning",
                table: "courses",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "publish_at",
                schema: "learning",
                table: "courses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "trainer",
                schema: "learning",
                table: "courses",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "learning",
                table: "courses",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "approved_at",
                schema: "learning",
                table: "content_items",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "approved_by",
                schema: "learning",
                table: "content_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "category",
                schema: "learning",
                table: "content_items",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "cohort_ids",
                schema: "learning",
                table: "content_items",
                type: "jsonb",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "downloads",
                schema: "learning",
                table: "content_items",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "expires_at",
                schema: "learning",
                table: "content_items",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "file_id",
                schema: "learning",
                table: "content_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "group_ids",
                schema: "learning",
                table: "content_items",
                type: "jsonb",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "owner",
                schema: "learning",
                table: "content_items",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "publish_at",
                schema: "learning",
                table: "content_items",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "shares",
                schema: "learning",
                table: "content_items",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "source_reference",
                schema: "learning",
                table: "content_items",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "status",
                schema: "learning",
                table: "content_items",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "uploaded_by",
                schema: "learning",
                table: "content_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "learning",
                table: "content_items",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "withdrawn_reason",
                schema: "learning",
                table: "content_items",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "content_events",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    content_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_content_events", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "files",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "text", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    size = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "text", nullable: false),
                    storage_key = table.Column<string>(type: "text", nullable: false),
                    purpose = table.Column<string>(type: "text", nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_files", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "learning_feedback",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    course_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lesson_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rating = table.Column<int>(type: "integer", nullable: false),
                    comment = table.Column<string>(type: "text", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_learning_feedback", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "mentor_profiles",
                schema: "learning",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expertise = table.Column<string>(type: "jsonb", nullable: false),
                    languages = table.Column<string>(type: "jsonb", nullable: false),
                    max_open_queries = table.Column<int>(type: "integer", nullable: false),
                    available = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mentor_profiles", x => x.user_id);
                });

            migrationBuilder.CreateTable(
                name: "post_comments",
                schema: "community",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    post_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    hidden = table.Column<bool>(type: "boolean", nullable: false),
                    reports = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_post_comments", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "reports",
                schema: "community",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reporter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    post_id = table.Column<Guid>(type: "uuid", nullable: true),
                    comment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolution = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reports", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "webinars",
                schema: "learning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    category = table.Column<string>(type: "text", nullable: true),
                    trainer = table.Column<string>(type: "text", nullable: false),
                    trainer_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    locale = table.Column<string>(type: "text", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    time_zone = table.Column<string>(type: "text", nullable: false),
                    provider = table.Column<string>(type: "text", nullable: false),
                    join_url = table.Column<string>(type: "text", nullable: true),
                    cohort_id = table.Column<Guid>(type: "uuid", nullable: true),
                    group_ids = table.Column<string>(type: "jsonb", nullable: false),
                    locales = table.Column<string>(type: "jsonb", nullable: false),
                    agent_ids = table.Column<string>(type: "jsonb", nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: true),
                    registration_required = table.Column<bool>(type: "boolean", nullable: false),
                    mandatory = table.Column<bool>(type: "boolean", nullable: false),
                    min_attendance_minutes = table.Column<int>(type: "integer", nullable: false),
                    recording_url = table.Column<string>(type: "text", nullable: true),
                    recording_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resources = table.Column<string>(type: "text", nullable: true),
                    quiz_lesson_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_webinars", x => x.id);
                    table.CheckConstraint("ck_webinar_times", "ends_at > starts_at");
                });

            migrationBuilder.CreateTable(
                name: "webinar_registrations",
                schema: "learning",
                columns: table => new
                {
                    webinar_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    minutes_present = table.Column<int>(type: "integer", nullable: true),
                    attended = table.Column<bool>(type: "boolean", nullable: false),
                    source = table.Column<int>(type: "integer", nullable: false),
                    corrected_by = table.Column<Guid>(type: "uuid", nullable: true),
                    correction_reason = table.Column<string>(type: "text", nullable: true),
                    rating = table.Column<int>(type: "integer", nullable: true),
                    feedback = table.Column<string>(type: "text", nullable: true),
                    feedback_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_webinar_registrations", x => new { x.webinar_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_webinar_registrations_webinars_webinar_id",
                        column: x => x.webinar_id,
                        principalSchema: "learning",
                        principalTable: "webinars",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_queries_assigned_to_status",
                schema: "learning",
                table: "queries",
                columns: new[] { "assigned_to", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_queries_number",
                schema: "learning",
                table: "queries",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_content_items_status_expires_at",
                schema: "learning",
                table: "content_items",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_content_events_content_id_kind",
                schema: "learning",
                table: "content_events",
                columns: new[] { "content_id", "kind" });

            migrationBuilder.CreateIndex(
                name: "ix_files_owner_id_purpose",
                schema: "platform",
                table: "files",
                columns: new[] { "owner_id", "purpose" });

            migrationBuilder.CreateIndex(
                name: "ix_files_storage_key",
                schema: "platform",
                table: "files",
                column: "storage_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_learning_feedback_user_id_course_id_lesson_id",
                schema: "learning",
                table: "learning_feedback",
                columns: new[] { "user_id", "course_id", "lesson_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_post_comments_post_id_created_at",
                schema: "community",
                table: "post_comments",
                columns: new[] { "post_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_reports_post_id_resolved_at",
                schema: "community",
                table: "reports",
                columns: new[] { "post_id", "resolved_at" });

            migrationBuilder.CreateIndex(
                name: "ix_webinar_registrations_user_id",
                schema: "learning",
                table: "webinar_registrations",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_webinars_series_id",
                schema: "learning",
                table: "webinars",
                column: "series_id");

            migrationBuilder.CreateIndex(
                name: "ix_webinars_starts_at",
                schema: "learning",
                table: "webinars",
                column: "starts_at");
            // Material that was already live stays live under the new approval workflow.
            migrationBuilder.Sql("UPDATE learning.content_items SET status = 2, approved_at = updated_at WHERE is_published;");
            // Older free-text query categories map to "other".
            migrationBuilder.Sql("UPDATE learning.queries SET category = 'other' WHERE category NOT IN ('product_knowledge','sales_objection','prospecting','customer_handling','case_study','underwriting','policy_servicing','claims','motivation','business_planning','other');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "content_events",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "files",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "learning_feedback",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "mentor_profiles",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "post_comments",
                schema: "community");

            migrationBuilder.DropTable(
                name: "reports",
                schema: "community");

            migrationBuilder.DropTable(
                name: "webinar_registrations",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "webinars",
                schema: "learning");

            migrationBuilder.DropIndex(
                name: "ix_queries_assigned_to_status",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropIndex(
                name: "ix_queries_number",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropIndex(
                name: "ix_content_items_status_expires_at",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "file_ids",
                schema: "learning",
                table: "query_messages");

            migrationBuilder.DropColumn(
                name: "internal",
                schema: "learning",
                table: "query_messages");

            migrationBuilder.DropColumn(
                name: "assignment_reason",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "closed_at",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "escalated_at",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "escalation_level",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "feedback",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "first_responded_at",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "first_response_due_at",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "locale",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "number",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "priority",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "rating",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "resolution_due_at",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "resolved_at",
                schema: "learning",
                table: "queries");

            migrationBuilder.DropColumn(
                name: "comments",
                schema: "community",
                table: "posts");

            migrationBuilder.DropColumn(
                name: "file_id",
                schema: "community",
                table: "posts");

            migrationBuilder.DropColumn(
                name: "group_id",
                schema: "community",
                table: "posts");

            migrationBuilder.DropColumn(
                name: "is_featured",
                schema: "community",
                table: "posts");

            migrationBuilder.DropColumn(
                name: "locale",
                schema: "community",
                table: "posts");

            migrationBuilder.DropColumn(
                name: "reports",
                schema: "community",
                table: "posts");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "community",
                table: "posts");

            migrationBuilder.DropColumn(
                name: "reaction",
                schema: "community",
                table: "post_cheers");

            migrationBuilder.DropColumn(
                name: "file_id",
                schema: "learning",
                table: "lessons");

            migrationBuilder.DropColumn(
                name: "archived_at",
                schema: "learning",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "category",
                schema: "learning",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "cohort_ids",
                schema: "learning",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "group_ids",
                schema: "learning",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "locale",
                schema: "learning",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "mandatory",
                schema: "learning",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "publish_at",
                schema: "learning",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "trainer",
                schema: "learning",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "learning",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "approved_at",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "approved_by",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "category",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "cohort_ids",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "downloads",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "expires_at",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "file_id",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "group_ids",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "owner",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "publish_at",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "shares",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "source_reference",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "status",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "uploaded_by",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "learning",
                table: "content_items");

            migrationBuilder.DropColumn(
                name: "withdrawn_reason",
                schema: "learning",
                table: "content_items");
        }
    }
}
