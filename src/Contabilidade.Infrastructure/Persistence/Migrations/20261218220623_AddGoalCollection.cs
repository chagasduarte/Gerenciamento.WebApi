using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contabilidade.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGoalCollection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "GoalId",
                table: "transactions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Collecting",
                table: "goals",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "CollectingAmount",
                table: "goals",
                type: "TEXT",
                precision: 14,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "CollectingDay",
                table: "goals",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_transactions_GoalId",
                table: "transactions",
                column: "GoalId");

            migrationBuilder.AddForeignKey(
                name: "FK_transactions_goals_GoalId",
                table: "transactions",
                column: "GoalId",
                principalTable: "goals",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_transactions_goals_GoalId",
                table: "transactions");

            migrationBuilder.DropIndex(
                name: "IX_transactions_GoalId",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "GoalId",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "Collecting",
                table: "goals");

            migrationBuilder.DropColumn(
                name: "CollectingAmount",
                table: "goals");

            migrationBuilder.DropColumn(
                name: "CollectingDay",
                table: "goals");
        }
    }
}
