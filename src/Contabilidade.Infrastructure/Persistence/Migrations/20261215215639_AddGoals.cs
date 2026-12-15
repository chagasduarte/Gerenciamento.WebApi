using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contabilidade.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGoals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "goals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    Type = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    TargetAmount = table.Column<decimal>(type: "TEXT", precision: 14, scale: 2, nullable: false),
                    MonthlyPlan = table.Column<decimal>(type: "TEXT", precision: 14, scale: 2, nullable: false),
                    SavedAmount = table.Column<decimal>(type: "TEXT", precision: 14, scale: 2, nullable: false),
                    Deadline = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    LegacyId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_goals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_goals_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_goals_UserId",
                table: "goals",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_goals_UserId_LegacyId",
                table: "goals",
                columns: new[] { "UserId", "LegacyId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "goals");
        }
    }
}
