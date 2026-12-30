using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Housing.Api.Migrations
{
    /// <inheritdoc />
    public partial class RoomOutOfService : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "OutOfService",
                table: "Rooms",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // الغرفة الخالية التي فيها سرير خارج الخدمة تصبح كلها خارج الخدمة. الغرفة المسكونة تبقى في الخدمة
            migrationBuilder.Sql("""
                UPDATE "Rooms" r SET "OutOfService" = true
                WHERE EXISTS (SELECT 1 FROM "Beds" b WHERE b."RoomId" = r."Id" AND b."OutOfService")
                  AND NOT EXISTS (SELECT 1 FROM "Beds" b JOIN "Assignments" a ON a."BedId" = b."Id" WHERE b."RoomId" = r."Id" AND a."Status" IN ('Reserved','Active','MovingOut'));
                """);

            migrationBuilder.DropColumn(
                name: "OutOfService",
                table: "Beds");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OutOfService",
                table: "Rooms");

            migrationBuilder.AddColumn<bool>(
                name: "OutOfService",
                table: "Beds",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }
    }
}
