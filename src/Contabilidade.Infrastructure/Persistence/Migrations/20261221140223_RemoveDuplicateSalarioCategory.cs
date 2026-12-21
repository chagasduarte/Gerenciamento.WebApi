using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contabilidade.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveDuplicateSalarioCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "categories",
                keyColumn: "Id",
                keyValue: new Guid("00000000-0000-0000-0001-000000000010"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "categories",
                columns: new[] { "Id", "Color", "CreatedAt", "Icon", "LegacyId", "Name", "Priority", "Type", "UserId" },
                values: new object[] { new Guid("00000000-0000-0000-0001-000000000010"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "pricetag-outline", 10, "salario", null, "Income", null });
        }
    }
}
