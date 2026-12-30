using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sureshot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PointsAndPush : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pushed_at",
                schema: "core",
                table: "notifications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "point_entries",
                schema: "governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    points = table.Column<int>(type: "integer", nullable: false),
                    rule_code = table.Column<string>(type: "text", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: false),
                    source_key = table.Column<string>(type: "text", nullable: false),
                    by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_point_entries", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "point_rules",
                schema: "governance",
                columns: table => new
                {
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    points = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_point_rules", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "shop_items",
                schema: "governance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    icon = table.Column<string>(type: "text", nullable: false),
                    cost = table.Column<int>(type: "integer", nullable: false),
                    stock = table.Column<int>(type: "integer", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shop_items", x => x.id);
                    table.CheckConstraint("ck_shop_cost", "cost > 0");
                    table.CheckConstraint("ck_shop_stock", "stock IS NULL OR stock >= 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_point_entries_at",
                schema: "governance",
                table: "point_entries",
                column: "at");

            migrationBuilder.CreateIndex(
                name: "ix_point_entries_user_id_source_key",
                schema: "governance",
                table: "point_entries",
                columns: new[] { "user_id", "source_key" },
                unique: true);

            // Points are a ledger: entries are added, never changed. (Deletes stay possible for a data-erasure request.)
            // Older message templates and notifications pointed at pages that do not exist; send them to the right ones.
            migrationBuilder.Sql(@"
CREATE TRIGGER trg_point_entries_append_only BEFORE UPDATE ON governance.point_entries FOR EACH ROW EXECUTE FUNCTION governance.reject_change();
UPDATE core.notifications SET pushed_at = created_at WHERE pushed_at IS NULL;
DO $$
DECLARE r record;
BEGIN
  FOR r IN SELECT table_schema, table_name FROM information_schema.columns
           WHERE column_name = 'link' AND table_name IN ('notifications', 'notification_templates', 'notification_deliveries') LOOP
    EXECUTE format('UPDATE %I.%I SET link = CASE link WHEN ''/today'' THEN ''/home'' WHEN ''/report'' THEN ''/home#report'' WHEN ''/goals'' THEN ''/plan'' WHEN ''/me/privacy'' THEN ''/more/privacy'' ELSE link END WHERE link IN (''/today'', ''/report'', ''/goals'', ''/me/privacy'')', r.table_schema, r.table_name);
  END LOOP;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "point_entries",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "point_rules",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "shop_items",
                schema: "governance");

            migrationBuilder.DropColumn(
                name: "pushed_at",
                schema: "core",
                table: "notifications");
        }
    }
}
