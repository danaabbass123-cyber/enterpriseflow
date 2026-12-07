using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace EnterpriseFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMembershipAndRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Roles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsBuiltIn = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Roles_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrganizationMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ManagerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    JoinedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrganizationMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrganizationMembers_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrganizationMembers_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrganizationMembers_Users_ManagerUserId",
                        column: x => x.ManagerUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrganizationMembers_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RolePermissions",
                columns: table => new
                {
                    RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PermissionCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RolePermissions", x => new { x.RoleId, x.PermissionCode });
                    table.ForeignKey(
                        name: "FK_RolePermissions_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Roles",
                columns: new[] { "Id", "IsBuiltIn", "Name", "OrganizationId" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000000001"), true, "Owner", null },
                    { new Guid("00000000-0000-0000-0000-000000000002"), true, "Admin", null },
                    { new Guid("00000000-0000-0000-0000-000000000003"), true, "Project manager", null },
                    { new Guid("00000000-0000-0000-0000-000000000004"), true, "Member", null },
                    { new Guid("00000000-0000-0000-0000-000000000005"), true, "Approver", null }
                });

            migrationBuilder.InsertData(
                table: "RolePermissions",
                columns: new[] { "PermissionCode", "RoleId" },
                values: new object[,]
                {
                    { "audit.view", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "comments.create", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "members.invite", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "members.manage", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "org.manage", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "projects.create", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "projects.delete", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "projects.update", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "reports.view", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "requests.approve", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "requests.submit", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "tasks.assign", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "tasks.create", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "tasks.update", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "workflows.manage", new Guid("00000000-0000-0000-0000-000000000001") },
                    { "audit.view", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "comments.create", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "members.invite", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "members.manage", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "org.manage", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "projects.create", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "projects.delete", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "projects.update", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "reports.view", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "requests.approve", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "requests.submit", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "tasks.assign", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "tasks.create", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "tasks.update", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "workflows.manage", new Guid("00000000-0000-0000-0000-000000000002") },
                    { "comments.create", new Guid("00000000-0000-0000-0000-000000000003") },
                    { "projects.create", new Guid("00000000-0000-0000-0000-000000000003") },
                    { "projects.delete", new Guid("00000000-0000-0000-0000-000000000003") },
                    { "projects.update", new Guid("00000000-0000-0000-0000-000000000003") },
                    { "reports.view", new Guid("00000000-0000-0000-0000-000000000003") },
                    { "requests.submit", new Guid("00000000-0000-0000-0000-000000000003") },
                    { "tasks.assign", new Guid("00000000-0000-0000-0000-000000000003") },
                    { "tasks.create", new Guid("00000000-0000-0000-0000-000000000003") },
                    { "tasks.update", new Guid("00000000-0000-0000-0000-000000000003") },
                    { "comments.create", new Guid("00000000-0000-0000-0000-000000000004") },
                    { "requests.submit", new Guid("00000000-0000-0000-0000-000000000004") },
                    { "tasks.update", new Guid("00000000-0000-0000-0000-000000000004") },
                    { "comments.create", new Guid("00000000-0000-0000-0000-000000000005") },
                    { "reports.view", new Guid("00000000-0000-0000-0000-000000000005") },
                    { "requests.approve", new Guid("00000000-0000-0000-0000-000000000005") },
                    { "requests.submit", new Guid("00000000-0000-0000-0000-000000000005") }
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationMembers_ManagerUserId",
                table: "OrganizationMembers",
                column: "ManagerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationMembers_OrganizationId_UserId",
                table: "OrganizationMembers",
                columns: new[] { "OrganizationId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationMembers_RoleId",
                table: "OrganizationMembers",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationMembers_UserId",
                table: "OrganizationMembers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Roles_OrganizationId_Name",
                table: "Roles",
                columns: new[] { "OrganizationId", "Name" },
                unique: true,
                filter: "[OrganizationId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrganizationMembers");

            migrationBuilder.DropTable(
                name: "RolePermissions");

            migrationBuilder.DropTable(
                name: "Roles");
        }
    }
}
