using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SqlFlow.Delivery.Data.Migrations
{
    /// <inheritdoc />
    public partial class DimensionLookupHow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "How",
                schema: "osdu",
                table: "DimensionElement",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "How",
                schema: "osdu",
                table: "DimensionAttribute",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "How",
                schema: "osdu",
                table: "DimensionElement");

            migrationBuilder.DropColumn(
                name: "How",
                schema: "osdu",
                table: "DimensionAttribute");
        }
    }
}
