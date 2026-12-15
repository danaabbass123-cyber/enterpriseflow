using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EnterpriseFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReportIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_TaskActivities_Completions",
                table: "TaskActivities",
                columns: new[] { "OrganizationId", "CreatedAt" },
                filter: "[Kind] = N'Changed' AND [Field] = N'Status' AND [NewValue] = N'Done'")
                .Annotation("SqlServer:Include", new[] { "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_TaskActivities_Feed",
                table: "TaskActivities",
                columns: new[] { "OrganizationId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TaskActivities_Completions",
                table: "TaskActivities");

            migrationBuilder.DropIndex(
                name: "IX_TaskActivities_Feed",
                table: "TaskActivities");
        }
    }
}
