using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Contabilidade.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CategoryId",
                table: "transactions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubcategoryId",
                table: "transactions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "categories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    Type = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    Color = table.Column<string>(type: "TEXT", maxLength: 7, nullable: false),
                    Icon = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    LegacyId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_categories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_categories_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "subcategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CategoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    Color = table.Column<string>(type: "TEXT", maxLength: 7, nullable: false),
                    Icon = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    LegacyId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subcategories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_subcategories_categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_subcategories_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "categories",
                columns: new[] { "Id", "Color", "CreatedAt", "Icon", "LegacyId", "Name", "Type", "UserId" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0001-000000000001"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "restaurant-outline", 1, "Alimentação", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000002"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "home-outline", 2, "Moradia", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000003"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "car-outline", 3, "Transporte", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000004"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "medkit-outline", 4, "Saúde", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000005"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "school-outline", 5, "Educação", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000006"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "game-controller-outline", 6, "Lazer", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000007"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "cash-outline", 7, "Salário", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000008"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "trending-up-outline", 8, "Investimentos", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000009"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "ellipsis-horizontal-outline", 9, "Outros", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000010"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "pricetag-outline", 10, "salario", "Expense", null }
                });

            migrationBuilder.InsertData(
                table: "subcategories",
                columns: new[] { "Id", "CategoryId", "Color", "CreatedAt", "Icon", "LegacyId", "Name", "UserId" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0002-000000000001"), new Guid("00000000-0000-0000-0001-000000000008"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "bar-chart-outline", 1, "Renda Fixa / Ações", null },
                    { new Guid("00000000-0000-0000-0002-000000000002"), new Guid("00000000-0000-0000-0001-000000000001"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "fast-food-outline", 2, "Restaurante / Delivery", null },
                    { new Guid("00000000-0000-0000-0002-000000000003"), new Guid("00000000-0000-0000-0001-000000000005"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "book-outline", 3, "Cursos & Livros", null },
                    { new Guid("00000000-0000-0000-0002-000000000004"), new Guid("00000000-0000-0000-0001-000000000002"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "flash-outline", 4, "Energia Elétrica", null },
                    { new Guid("00000000-0000-0000-0002-000000000005"), new Guid("00000000-0000-0000-0001-000000000004"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "fitness-outline", 5, "Consultas / Exames", null },
                    { new Guid("00000000-0000-0000-0002-000000000006"), new Guid("00000000-0000-0000-0001-000000000006"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "film-outline", 6, "Viagens & Cinema", null },
                    { new Guid("00000000-0000-0000-0002-000000000007"), new Guid("00000000-0000-0000-0001-000000000002"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "wifi-outline", 7, "Internet & TV", null },
                    { new Guid("00000000-0000-0000-0002-000000000008"), new Guid("00000000-0000-0000-0001-000000000001"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "cart-outline", 8, "Supermercado", null },
                    { new Guid("00000000-0000-0000-0002-000000000009"), new Guid("00000000-0000-0000-0001-000000000002"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "key-outline", 9, "Aluguel / Condomínio", null },
                    { new Guid("00000000-0000-0000-0002-000000000010"), new Guid("00000000-0000-0000-0001-000000000003"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "speedometer-outline", 10, "Combustível", null },
                    { new Guid("00000000-0000-0000-0002-000000000011"), new Guid("00000000-0000-0000-0001-000000000004"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "bandage-outline", 11, "Farmácia", null },
                    { new Guid("00000000-0000-0000-0002-000000000012"), new Guid("00000000-0000-0000-0001-000000000002"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "water-outline", 12, "Água & Saneamento", null },
                    { new Guid("00000000-0000-0000-0002-000000000013"), new Guid("00000000-0000-0000-0001-000000000007"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "wallet-outline", 13, "Salário Mensal", null },
                    { new Guid("00000000-0000-0000-0002-000000000014"), new Guid("00000000-0000-0000-0001-000000000003"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "bus-outline", 14, "Transporte Público / App", null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_transactions_CategoryId",
                table: "transactions",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_transactions_SubcategoryId",
                table: "transactions",
                column: "SubcategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_categories_UserId",
                table: "categories",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_categories_UserId_LegacyId",
                table: "categories",
                columns: new[] { "UserId", "LegacyId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_categories_UserId_Name_Type",
                table: "categories",
                columns: new[] { "UserId", "Name", "Type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_subcategories_CategoryId",
                table: "subcategories",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_subcategories_UserId",
                table: "subcategories",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_subcategories_UserId_CategoryId_Name",
                table: "subcategories",
                columns: new[] { "UserId", "CategoryId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_subcategories_UserId_LegacyId",
                table: "subcategories",
                columns: new[] { "UserId", "LegacyId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_transactions_categories_CategoryId",
                table: "transactions",
                column: "CategoryId",
                principalTable: "categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_transactions_subcategories_SubcategoryId",
                table: "transactions",
                column: "SubcategoryId",
                principalTable: "subcategories",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_transactions_categories_CategoryId",
                table: "transactions");

            migrationBuilder.DropForeignKey(
                name: "FK_transactions_subcategories_SubcategoryId",
                table: "transactions");

            migrationBuilder.DropTable(
                name: "subcategories");

            migrationBuilder.DropTable(
                name: "categories");

            migrationBuilder.DropIndex(
                name: "IX_transactions_CategoryId",
                table: "transactions");

            migrationBuilder.DropIndex(
                name: "IX_transactions_SubcategoryId",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "CategoryId",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "SubcategoryId",
                table: "transactions");
        }
    }
}
