using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserRoleTenantAndSoftDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_user_roles",
                table: "user_roles");

            migrationBuilder.AddColumn<Guid>(
                name: "Id",
                table: "user_roles",
                type: "uuid",
                nullable: false,
                defaultValueSql: "gen_random_uuid()");

            // Existing rows got their ids from the default above; new ids come from the domain.
            migrationBuilder.Sql("ALTER TABLE user_roles ALTER COLUMN \"Id\" DROP DEFAULT;");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "user_roles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DeletedBy",
                table: "user_roles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "user_roles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "user_roles",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.Sql(
                "UPDATE user_roles r SET \"TenantId\" = u.\"TenantId\" FROM users u WHERE u.\"Id\" = r.\"UserId\";");

            migrationBuilder.AddPrimaryKey(
                name: "PK_user_roles",
                table: "user_roles",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_user_roles_TenantId",
                table: "user_roles",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_user_roles_UserId_Role",
                table: "user_roles",
                columns: new[] { "UserId", "Role" },
                unique: true,
                filter: "\"IsDeleted\" = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_user_roles",
                table: "user_roles");

            migrationBuilder.DropIndex(
                name: "IX_user_roles_TenantId",
                table: "user_roles");

            migrationBuilder.DropIndex(
                name: "IX_user_roles_UserId_Role",
                table: "user_roles");

            // The old key allows one row per role, so removed roles cannot be kept.
            migrationBuilder.Sql("DELETE FROM user_roles WHERE \"IsDeleted\";");

            migrationBuilder.DropColumn(
                name: "Id",
                table: "user_roles");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "user_roles");

            migrationBuilder.DropColumn(
                name: "DeletedBy",
                table: "user_roles");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "user_roles");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "user_roles");

            migrationBuilder.AddPrimaryKey(
                name: "PK_user_roles",
                table: "user_roles",
                columns: new[] { "UserId", "Role" });
        }
    }
}
