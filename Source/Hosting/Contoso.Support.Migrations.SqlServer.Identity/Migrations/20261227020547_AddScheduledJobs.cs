using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contoso.Support.Migrations.SqlServer.Identity.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduledJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ScheduledJobs",
                schema: "dbo",
                columns: table => new
                {
                    JobName = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    CronExpression = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    NextRunOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastRunOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastOutcome = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    LastDurationMs = table.Column<long>(type: "bigint", nullable: true),
                    LockedUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LockToken = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduledJobs", x => x.JobName);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledJobs_NextRunOn",
                schema: "dbo",
                table: "ScheduledJobs",
                column: "NextRunOn")
                .Annotation("SqlServer:Include", new[] { "LockedUntil", "LockToken" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ScheduledJobs",
                schema: "dbo");
        }
    }
}
