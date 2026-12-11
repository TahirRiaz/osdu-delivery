using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SqlFlow.Delivery.Data.Migrations
{
    /// <summary>
    /// Adds what a removal run that reads the record table's deleted marks found SQLFlow's key match had withheld
    /// (<c>RemovalRun.MarksWithheld</c>, the rows; <c>RemovalRun.KeyMatchNote</c>, the key match's note as SQLFlow left it on the
    /// table), so the Removals page, the command line and the MCP server say why a removal of the marks found fewer keys
    /// removed than the source lost. Null for every run before.
    /// </summary>
    public partial class RemovalRunWithheldMarks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "KeyMatchNote",
                schema: "osdu",
                table: "RemovalRun",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "MarksWithheld",
                schema: "osdu",
                table: "RemovalRun",
                type: "bigint",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "KeyMatchNote",
                schema: "osdu",
                table: "RemovalRun");

            migrationBuilder.DropColumn(
                name: "MarksWithheld",
                schema: "osdu",
                table: "RemovalRun");
        }
    }
}
