using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Contabilidade.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    PictureUrl = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    LastLoginAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    cpf = table.Column<string>(type: "varchar(11)", maxLength: 11, nullable: true),
                    TermsAcceptedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    RegisteredAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    email = table.Column<string>(type: "varchar(254)", maxLength: 254, nullable: false),
                    login_provider = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    login_subject = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "accounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Name = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false),
                    Type = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    Balance = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_accounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_accounts_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "cards",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Name = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false),
                    Limit = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    InvoiceDay = table.Column<int>(type: "int", nullable: false),
                    DueDay = table.Column<int>(type: "int", nullable: true),
                    Brand = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: true),
                    Color = table.Column<string>(type: "varchar(7)", maxLength: 7, nullable: true),
                    LegacyId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_cards_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "categories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Name = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false),
                    Type = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    Color = table.Column<string>(type: "varchar(7)", maxLength: 7, nullable: false),
                    Icon = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    Priority = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: true),
                    LegacyId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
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
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "goals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Name = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false),
                    Type = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    TargetAmount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    MonthlyPlan = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    SavedAmount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    Deadline = table.Column<DateOnly>(type: "date", nullable: false),
                    Collecting = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    CollectingAmount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    CollectingDay = table.Column<int>(type: "int", nullable: false),
                    LegacyId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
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
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "import_jobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Total = table.Column<int>(type: "int", nullable: false),
                    Processed = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    Error = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_jobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_import_jobs_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "investments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Name = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false),
                    Type = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    Institution = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: true),
                    InvestedAmount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    CurrentValue = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_investments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_investments_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "loans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Institution = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    Principal = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    MonthlyRate = table.Column<decimal>(type: "decimal(8,4)", precision: 8, scale: 4, nullable: false),
                    Status = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    ContractedAt = table.Column<DateOnly>(type: "date", nullable: false),
                    LegacyId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_loans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_loans_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "user_linked_logins",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    Provider = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    Subject = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_linked_logins", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_linked_logins_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "subcategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    CategoryId = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Name = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false),
                    Color = table.Column<string>(type: "varchar(7)", maxLength: 7, nullable: false),
                    Icon = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    LegacyId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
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
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "loan_installments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    LoanId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    OriginalAmount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    PrincipalComponent = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    InterestComponent = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_loan_installments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_loan_installments_loans_LoanId",
                        column: x => x.LoanId,
                        principalTable: "loans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "loan_payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    LoanId = table.Column<Guid>(type: "char(36)", nullable: false),
                    InstallmentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AmountPaid = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    PenaltyInterest = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    Method = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_loan_payments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_loan_payments_loans_LoanId",
                        column: x => x.LoanId,
                        principalTable: "loans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "budget_template_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CategoryId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SubcategoryId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Type = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_budget_template_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_budget_template_items_categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_budget_template_items_subcategories_SubcategoryId",
                        column: x => x.SubcategoryId,
                        principalTable: "subcategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_budget_template_items_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "budgets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CategoryId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SubcategoryId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Type = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    LegacyId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_budgets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_budgets_categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_budgets_subcategories_SubcategoryId",
                        column: x => x.SubcategoryId,
                        principalTable: "subcategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_budgets_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "transactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Type = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    Description = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    PlannedAmount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    CardId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CategoryId = table.Column<Guid>(type: "char(36)", nullable: true),
                    SubcategoryId = table.Column<Guid>(type: "char(36)", nullable: true),
                    RecurrenceId = table.Column<Guid>(type: "char(36)", nullable: true),
                    RecurrenceEnd = table.Column<DateOnly>(type: "date", nullable: true),
                    IsSkipped = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    InstallmentGroupId = table.Column<Guid>(type: "char(36)", nullable: true),
                    InstallmentNumber = table.Column<int>(type: "int", nullable: true),
                    InstallmentTotal = table.Column<int>(type: "int", nullable: true),
                    GoalId = table.Column<Guid>(type: "char(36)", nullable: true),
                    LegacyId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_transactions_cards_CardId",
                        column: x => x.CardId,
                        principalTable: "cards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_transactions_categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_transactions_goals_GoalId",
                        column: x => x.GoalId,
                        principalTable: "goals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_transactions_subcategories_SubcategoryId",
                        column: x => x.SubcategoryId,
                        principalTable: "subcategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_transactions_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.InsertData(
                table: "categories",
                columns: new[] { "Id", "Color", "CreatedAt", "Icon", "LegacyId", "Name", "Priority", "Type", "UserId" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0001-000000000001"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "restaurant-outline", 1, "Alimentação", "Essential", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000002"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "home-outline", 2, "Moradia", "Essential", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000003"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "car-outline", 3, "Transporte", "Essential", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000004"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "medkit-outline", 4, "Saúde", "Essential", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000005"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "school-outline", 5, "Educação", "Important", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000006"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "game-controller-outline", 6, "Lazer", "Superfluous", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000007"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "cash-outline", 7, "Salário", null, "Income", null },
                    { new Guid("00000000-0000-0000-0001-000000000008"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "trending-up-outline", 8, "Investimentos", "Important", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000009"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "ellipsis-horizontal-outline", 9, "Outros", "Important", "Expense", null },
                    { new Guid("00000000-0000-0000-0001-000000000010"), "#3880ff", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "pricetag-outline", 10, "salario", null, "Income", null }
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
                name: "IX_accounts_UserId",
                table: "accounts",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_budget_template_items_CategoryId",
                table: "budget_template_items",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_budget_template_items_SubcategoryId",
                table: "budget_template_items",
                column: "SubcategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_budget_template_items_UserId",
                table: "budget_template_items",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_budgets_CategoryId",
                table: "budgets",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_budgets_SubcategoryId",
                table: "budgets",
                column: "SubcategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_budgets_UserId_LegacyId",
                table: "budgets",
                columns: new[] { "UserId", "LegacyId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_budgets_UserId_Month",
                table: "budgets",
                columns: new[] { "UserId", "Month" });

            migrationBuilder.CreateIndex(
                name: "IX_cards_UserId",
                table: "cards",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_cards_UserId_LegacyId",
                table: "cards",
                columns: new[] { "UserId", "LegacyId" },
                unique: true);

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
                name: "IX_goals_UserId",
                table: "goals",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_goals_UserId_LegacyId",
                table: "goals",
                columns: new[] { "UserId", "LegacyId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_import_jobs_UserId",
                table: "import_jobs",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_investments_UserId",
                table: "investments",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_installments_LoanId_Number",
                table: "loan_installments",
                columns: new[] { "LoanId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_loan_payments_InstallmentId",
                table: "loan_payments",
                column: "InstallmentId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_payments_LoanId",
                table: "loan_payments",
                column: "LoanId");

            migrationBuilder.CreateIndex(
                name: "IX_loans_UserId",
                table: "loans",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_loans_UserId_LegacyId",
                table: "loans",
                columns: new[] { "UserId", "LegacyId" },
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

            migrationBuilder.CreateIndex(
                name: "IX_transactions_CardId",
                table: "transactions",
                column: "CardId");

            migrationBuilder.CreateIndex(
                name: "IX_transactions_CategoryId",
                table: "transactions",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_transactions_GoalId",
                table: "transactions",
                column: "GoalId");

            migrationBuilder.CreateIndex(
                name: "IX_transactions_RecurrenceId",
                table: "transactions",
                column: "RecurrenceId");

            migrationBuilder.CreateIndex(
                name: "IX_transactions_SubcategoryId",
                table: "transactions",
                column: "SubcategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_transactions_UserId_Date",
                table: "transactions",
                columns: new[] { "UserId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_transactions_UserId_LegacyId",
                table: "transactions",
                columns: new[] { "UserId", "LegacyId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_linked_logins_Provider_Subject",
                table: "user_linked_logins",
                columns: new[] { "Provider", "Subject" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_linked_logins_UserId",
                table: "user_linked_logins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_users_cpf",
                table: "users",
                column: "cpf",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "accounts");

            migrationBuilder.DropTable(
                name: "budget_template_items");

            migrationBuilder.DropTable(
                name: "budgets");

            migrationBuilder.DropTable(
                name: "import_jobs");

            migrationBuilder.DropTable(
                name: "investments");

            migrationBuilder.DropTable(
                name: "loan_installments");

            migrationBuilder.DropTable(
                name: "loan_payments");

            migrationBuilder.DropTable(
                name: "transactions");

            migrationBuilder.DropTable(
                name: "user_linked_logins");

            migrationBuilder.DropTable(
                name: "loans");

            migrationBuilder.DropTable(
                name: "cards");

            migrationBuilder.DropTable(
                name: "goals");

            migrationBuilder.DropTable(
                name: "subcategories");

            migrationBuilder.DropTable(
                name: "categories");

            migrationBuilder.DropTable(
                name: "users");
        }
    }
}
