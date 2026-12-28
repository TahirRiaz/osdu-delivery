using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SqlFlow.Delivery.Data.Migrations
{
    /// <inheritdoc />
    public partial class RecordBulkNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClaimBulkNames",
                schema: "osdu",
                table: "RecordEvent",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BulkNames",
                schema: "osdu",
                table: "Record",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PendingBulkNames",
                schema: "osdu",
                table: "Record",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BulkNames",
                schema: "osdu",
                table: "Attempt",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClaimBulkNames",
                schema: "osdu",
                table: "RecordEvent");

            migrationBuilder.DropColumn(
                name: "BulkNames",
                schema: "osdu",
                table: "Record");

            migrationBuilder.DropColumn(
                name: "PendingBulkNames",
                schema: "osdu",
                table: "Record");

            migrationBuilder.DropColumn(
                name: "BulkNames",
                schema: "osdu",
                table: "Attempt");
        }
    }
}
