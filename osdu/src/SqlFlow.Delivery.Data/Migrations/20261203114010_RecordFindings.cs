using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SqlFlow.Delivery.Data.Migrations
{
    /// <inheritdoc />
    public partial class RecordFindings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FindingsJson",
                schema: "osdu",
                table: "RecordEvent",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FindingCount",
                schema: "osdu",
                table: "Record",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RecordFinding",
                schema: "osdu",
                columns: table => new
                {
                    PartitionId = table.Column<short>(type: "smallint", nullable: false),
                    FindingId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FlowId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeliveryKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FindingHash = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Property = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Rule = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    FoundUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecordFinding", x => new { x.PartitionId, x.FindingId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Record_FindingsUnsorted",
                schema: "osdu",
                table: "Record",
                columns: new[] { "PartitionId", "FlowId" },
                filter: "[FindingCount] IS NULL AND [ValidationOutcome] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "ValidationOutcome", "ValidatedUtc", "AssertionFailures" });

            migrationBuilder.CreateIndex(
                name: "IX_RecordFinding_Issue",
                schema: "osdu",
                table: "RecordFinding",
                columns: new[] { "PartitionId", "FlowId", "FindingHash", "FoundUtc", "DeliveryKey" });

            migrationBuilder.CreateIndex(
                name: "IX_RecordFinding_Record",
                schema: "osdu",
                table: "RecordFinding",
                columns: new[] { "PartitionId", "FlowId", "DeliveryKey", "FindingHash" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecordFinding",
                schema: "osdu");

            migrationBuilder.DropIndex(
                name: "IX_Record_FindingsUnsorted",
                schema: "osdu",
                table: "Record");

            migrationBuilder.DropColumn(
                name: "FindingsJson",
                schema: "osdu",
                table: "RecordEvent");

            migrationBuilder.DropColumn(
                name: "FindingCount",
                schema: "osdu",
                table: "Record");
        }
    }
}
