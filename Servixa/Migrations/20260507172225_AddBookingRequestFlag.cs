using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Servixa.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingRequestFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsBookingRequest",
                table: "Messages",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Payments_JobId",
                table: "Payments",
                column: "JobId");

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_Jobs_JobId",
                table: "Payments",
                column: "JobId",
                principalTable: "Jobs",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Payments_Jobs_JobId",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_Payments_JobId",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "IsBookingRequest",
                table: "Messages");
        }
    }
}
