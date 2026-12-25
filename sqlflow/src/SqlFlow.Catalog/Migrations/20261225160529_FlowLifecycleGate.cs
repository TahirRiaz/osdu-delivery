using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SqlFlow.Catalog.Migrations
{
    /// <summary>
    /// Adds the lifecycle an environment asks its flows to have reached (<c>Repo.RequiredLifecycle</c>, null while every flow is
    /// taken) and the flows a repository's last sync ignored for it (<c>IgnoredPipeline</c>), which the repository's page lists.
    /// Every repository starts out taking every flow, as it did, until a sync that knows its environment says otherwise.
    /// </summary>
    public partial class FlowLifecycleGate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RequiredLifecycle",
                schema: "catalog",
                table: "Repo",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IgnoredPipeline",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RepoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Batch = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    RelativePath = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false),
                    Lifecycle = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    SinceUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IgnoredPipeline", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IgnoredPipeline_RepoId_Name",
                schema: "catalog",
                table: "IgnoredPipeline",
                columns: new[] { "RepoId", "Name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IgnoredPipeline",
                schema: "catalog");

            migrationBuilder.DropColumn(
                name: "RequiredLifecycle",
                schema: "catalog",
                table: "Repo");
        }
    }
}
