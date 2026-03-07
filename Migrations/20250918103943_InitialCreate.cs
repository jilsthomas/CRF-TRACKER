using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CRFTracker.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DeveloperAssignments_CRFs_CRFId1",
                table: "DeveloperAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_Remarks_CRFs_CRFId1",
                table: "Remarks");

            migrationBuilder.DropForeignKey(
                name: "FK_TesterAssignments_CRFs_CRFId1",
                table: "TesterAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_ToDoTasks_ToDoLists_ToDoListId1",
                table: "ToDoTasks");

            migrationBuilder.DropIndex(
                name: "IX_ToDoTasks_ToDoListId1",
                table: "ToDoTasks");

            migrationBuilder.DropIndex(
                name: "IX_TesterAssignments_CRFId1",
                table: "TesterAssignments");

            migrationBuilder.DropIndex(
                name: "IX_Remarks_CRFId1",
                table: "Remarks");

            migrationBuilder.DropIndex(
                name: "IX_DeveloperAssignments_CRFId1",
                table: "DeveloperAssignments");

            migrationBuilder.DropColumn(
                name: "ToDoListId1",
                table: "ToDoTasks");

            migrationBuilder.DropColumn(
                name: "ToDoListId2",
                table: "ToDoTasks");

            migrationBuilder.DropColumn(
                name: "CRFId1",
                table: "TesterAssignments");

            migrationBuilder.DropColumn(
                name: "CRFId2",
                table: "TesterAssignments");

            migrationBuilder.DropColumn(
                name: "CRFId1",
                table: "Remarks");

            migrationBuilder.DropColumn(
                name: "CRFId2",
                table: "Remarks");

            migrationBuilder.DropColumn(
                name: "CRFId1",
                table: "DeveloperAssignments");

            migrationBuilder.DropColumn(
                name: "CRFId2",
                table: "DeveloperAssignments");

            migrationBuilder.AlterColumn<string>(
                name: "EmpCode",
                table: "AuditLogs",
                type: "nvarchar(6)",
                maxLength: 6,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ToDoListId1",
                table: "ToDoTasks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ToDoListId2",
                table: "ToDoTasks",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CRFId1",
                table: "TesterAssignments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CRFId2",
                table: "TesterAssignments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CRFId1",
                table: "Remarks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CRFId2",
                table: "Remarks",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CRFId1",
                table: "DeveloperAssignments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CRFId2",
                table: "DeveloperAssignments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<string>(
                name: "EmpCode",
                table: "AuditLogs",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(6)",
                oldMaxLength: 6);

            migrationBuilder.CreateIndex(
                name: "IX_ToDoTasks_ToDoListId1",
                table: "ToDoTasks",
                column: "ToDoListId1");

            migrationBuilder.CreateIndex(
                name: "IX_TesterAssignments_CRFId1",
                table: "TesterAssignments",
                column: "CRFId1");

            migrationBuilder.CreateIndex(
                name: "IX_Remarks_CRFId1",
                table: "Remarks",
                column: "CRFId1");

            migrationBuilder.CreateIndex(
                name: "IX_DeveloperAssignments_CRFId1",
                table: "DeveloperAssignments",
                column: "CRFId1");

            migrationBuilder.AddForeignKey(
                name: "FK_DeveloperAssignments_CRFs_CRFId1",
                table: "DeveloperAssignments",
                column: "CRFId1",
                principalTable: "CRFs",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Remarks_CRFs_CRFId1",
                table: "Remarks",
                column: "CRFId1",
                principalTable: "CRFs",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_TesterAssignments_CRFs_CRFId1",
                table: "TesterAssignments",
                column: "CRFId1",
                principalTable: "CRFs",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_ToDoTasks_ToDoLists_ToDoListId1",
                table: "ToDoTasks",
                column: "ToDoListId1",
                principalTable: "ToDoLists",
                principalColumn: "Id");
        }
    }
}
