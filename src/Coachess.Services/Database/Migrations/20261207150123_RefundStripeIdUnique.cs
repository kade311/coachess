using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Coachess.Services.Database.Migrations
{
    /// <inheritdoc />
    public partial class RefundStripeIdUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Refunds_StripeRefundId",
                table: "Refunds",
                column: "StripeRefundId",
                unique: true,
                filter: "[StripeRefundId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Refunds_StripeRefundId",
                table: "Refunds");
        }
    }
}
