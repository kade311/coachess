using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Coachess.Services.Database.Migrations
{
    /// <inheritdoc />
    public partial class BilingualNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MessageBs",
                table: "Notifications",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TitleBs",
                table: "Notifications",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MessageBs",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "TitleBs",
                table: "Notifications");
        }
    }
}
