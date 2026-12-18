using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contabilidade.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTransactionPlannedAmount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PlannedAmount",
                table: "transactions",
                type: "TEXT",
                precision: 14,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PlannedAmount",
                table: "transactions");
        }
    }
}
