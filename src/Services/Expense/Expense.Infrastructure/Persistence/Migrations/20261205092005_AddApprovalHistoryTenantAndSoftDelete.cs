using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Expense.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddApprovalHistoryTenantAndSoftDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "approval_history",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DeletedBy",
                table: "approval_history",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "approval_history",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "approval_history",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.Sql(
                "UPDATE approval_history h SET \"TenantId\" = e.\"TenantId\" FROM expenses e WHERE e.\"Id\" = h.\"ExpenseId\";");

            migrationBuilder.CreateIndex(
                name: "IX_approval_history_TenantId",
                table: "approval_history",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_approval_history_TenantId",
                table: "approval_history");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "approval_history");

            migrationBuilder.DropColumn(
                name: "DeletedBy",
                table: "approval_history");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "approval_history");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "approval_history");
        }
    }
}
