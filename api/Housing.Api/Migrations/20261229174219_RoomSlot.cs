using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Housing.Api.Migrations
{
    /// <inheritdoc />
    public partial class RoomSlot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Slot",
                table: "Rooms",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_UnitId_Floor_Slot",
                table: "Rooms",
                columns: new[] { "UnitId", "Floor", "Slot" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Rooms_UnitId_Floor_Slot",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "Slot",
                table: "Rooms");
        }
    }
}
