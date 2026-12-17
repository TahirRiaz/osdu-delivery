using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SqlFlow.Delivery.Data.Migrations
{
    /// <summary>
    /// Adds how many of the keys a removal run tried to take out OSDU refused the flow's credentials, as no owner of the record
    /// (<c>RemovalRun.Refused</c>): they stay in OSDU, and an operator may leave them there. 0 for every run before, which counted
    /// them among those that failed.
    /// </summary>
    public partial class RemovalRunRefused : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "Refused",
                schema: "osdu",
                table: "RemovalRun",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Refused",
                schema: "osdu",
                table: "RemovalRun");
        }
    }
}
