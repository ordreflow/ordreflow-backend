using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CategoryHierarchyAndVisibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "parent_id",
                table: "catagories",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "visibility",
                table: "catagories",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "SelectedDepartments");

            migrationBuilder.CreateTable(
                name: "catagory_visible_departments",
                columns: table => new
                {
                    catagory_id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catagory_visible_departments", x => new { x.catagory_id, x.department_id });
                    table.ForeignKey(
                        name: "FK_catagory_visible_departments_catagories_catagory_id",
                        column: x => x.catagory_id,
                        principalTable: "catagories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_catagory_visible_departments_departments_department_id",
                        column: x => x.department_id,
                        principalTable: "departments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_catagories_parent_id",
                table: "catagories",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "IX_catagory_visible_departments_department_id",
                table: "catagory_visible_departments",
                column: "department_id");

            migrationBuilder.AddForeignKey(
                name: "FK_catagories_catagories_parent_id",
                table: "catagories",
                column: "parent_id",
                principalTable: "catagories",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_catagories_catagories_parent_id",
                table: "catagories");

            migrationBuilder.DropTable(
                name: "catagory_visible_departments");

            migrationBuilder.DropIndex(
                name: "IX_catagories_parent_id",
                table: "catagories");

            migrationBuilder.DropColumn(
                name: "parent_id",
                table: "catagories");

            migrationBuilder.DropColumn(
                name: "visibility",
                table: "catagories");
        }
    }
}
