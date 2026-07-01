using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Servixa.Migrations
{
    /// <inheritdoc />
    public partial class AddSaveTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Disputes_JobId",
                table: "Disputes",
                column: "JobId");

            migrationBuilder.AddForeignKey(
                name: "FK_Disputes_Jobs_JobId",
                table: "Disputes",
                column: "JobId",
                principalTable: "Jobs",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Disputes_Jobs_JobId",
                table: "Disputes");

            migrationBuilder.DropIndex(
                name: "IX_Disputes_JobId",
                table: "Disputes");
        }
    }
}
