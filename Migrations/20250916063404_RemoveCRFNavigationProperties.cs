using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CRFTracker.Migrations
{
    /// <inheritdoc />
    public partial class RemoveCRFNavigationProperties : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CRFs_Statuses_StatusId",
                table: "CRFs");

            migrationBuilder.DropForeignKey(
                name: "FK_CRFs_Statuses_StatusId1",
                table: "CRFs");

            migrationBuilder.DropIndex(
                name: "IX_CRFs_StatusId1",
                table: "CRFs");

            migrationBuilder.DropColumn(
                name: "StatusId1",
                table: "CRFs");

            migrationBuilder.AlterColumn<string>(
                name: "Remarks",
                table: "CRFs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "CRFs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CtoAction",
                table: "CRFs",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CtoActionAt",
                table: "CRFs",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CtoActionBy",
                table: "CRFs",
                type: "nvarchar(6)",
                maxLength: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeptHeadAction",
                table: "CRFs",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeptHeadActionAt",
                table: "CRFs",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeptHeadActionBy",
                table: "CRFs",
                type: "nvarchar(6)",
                maxLength: 6,
                nullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_CRFs_Statuses_StatusId",
                table: "CRFs",
                column: "StatusId",
                principalTable: "Statuses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CRFs_Statuses_StatusId",
                table: "CRFs");

            migrationBuilder.DropColumn(
                name: "CtoAction",
                table: "CRFs");

            migrationBuilder.DropColumn(
                name: "CtoActionAt",
                table: "CRFs");

            migrationBuilder.DropColumn(
                name: "CtoActionBy",
                table: "CRFs");

            migrationBuilder.DropColumn(
                name: "DeptHeadAction",
                table: "CRFs");

            migrationBuilder.DropColumn(
                name: "DeptHeadActionAt",
                table: "CRFs");

            migrationBuilder.DropColumn(
                name: "DeptHeadActionBy",
                table: "CRFs");

            migrationBuilder.AlterColumn<string>(
                name: "Remarks",
                table: "CRFs",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "CRFs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000);

            migrationBuilder.AddColumn<int>(
                name: "StatusId1",
                table: "CRFs",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CRFs_StatusId1",
                table: "CRFs",
                column: "StatusId1");

            migrationBuilder.AddForeignKey(
                name: "FK_CRFs_Statuses_StatusId",
                table: "CRFs",
                column: "StatusId",
                principalTable: "Statuses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CRFs_Statuses_StatusId1",
                table: "CRFs",
                column: "StatusId1",
                principalTable: "Statuses",
                principalColumn: "Id");
        }
    }
}
