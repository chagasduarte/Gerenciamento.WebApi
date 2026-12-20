using Contabilidade.Application.Auth;
using Contabilidade.Application.Budgets;
using Contabilidade.Application.Goals;
using Contabilidade.Application.Wealth;
using Contabilidade.Application.Loans;
using Contabilidade.Application.Reports;
using Contabilidade.Application.Cards;
using Contabilidade.Application.Categories;
using Contabilidade.Application.Transactions;
using Contabilidade.Application.Dashboard;
using Contabilidade.Application.Legacy;
using Microsoft.Extensions.DependencyInjection;

namespace Contabilidade.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection s)
    {
        s.AddScoped<CompleteOAuthLogin>();
        s.AddScoped<GetCurrentUser>();
        s.AddScoped<CompleteRegistration>();
        s.AddScoped<UpdateProfile>();
        s.AddScoped<RecurrenceWindow>();
        s.AddScoped<EvaluateExpense>();
        s.AddScoped<Ai.SuggestTransaction>();
        s.AddScoped<Ai.AskAgent>();
        s.AddScoped<SkipTransaction>();
        s.AddScoped<GetCardInvoice>();
        s.AddScoped<PayCardInvoice>();
        s.AddScoped<UpdateCardPurchase>();
        s.AddScoped<DeleteCardPurchase>();
        s.AddScoped<ListCards>();
        s.AddScoped<CreateCard>();
        s.AddScoped<UpdateCard>();
        s.AddScoped<GetYearProjection>();
        s.AddScoped<GetMonthSummary>();
        s.AddScoped<ListCategories>();
        s.AddScoped<CreateCategory>();
        s.AddScoped<UpdateCategory>();
        s.AddScoped<DeleteCategory>();
        s.AddScoped<CreateSubcategory>();
        s.AddScoped<UpdateSubcategory>();
        s.AddScoped<DeleteSubcategory>();
        s.AddScoped<ListMonthTransactions>();
        s.AddScoped<CreateTransaction>();
        s.AddScoped<UpdateTransaction>();
        s.AddScoped<SettleTransaction>();
        s.AddScoped<DeleteTransaction>();
        s.AddScoped<GetBudgetSummary>();
        s.AddScoped<CreateBudget>();
        s.AddScoped<CopyPreviousMonthBudgets>();
        s.AddScoped<UpdateBudget>();
        s.AddScoped<DeleteBudget>();
        s.AddScoped<ListLoans>();
        s.AddScoped<GetLoan>();
        s.AddScoped<CreateLoan>();
        s.AddScoped<PayLoanInstallment>();
        s.AddScoped<DeleteLoan>();
        s.AddScoped<ListAccounts>();
        s.AddScoped<CreateAccount>();
        s.AddScoped<UpdateAccount>();
        s.AddScoped<DeleteAccount>();
        s.AddScoped<ListInvestments>();
        s.AddScoped<CreateInvestment>();
        s.AddScoped<UpdateInvestment>();
        s.AddScoped<DeleteInvestment>();
        s.AddScoped<GetNetWorth>();
        s.AddScoped<Contabilidade.Application.Insights.GetSavingsTips>();
        s.AddScoped<Contabilidade.Application.Imports.PreviewStatement>();
        s.AddScoped<Contabilidade.Application.Imports.SubmitStatementImport>();
        s.AddScoped<Contabilidade.Application.Imports.GetImportJob>();
        s.AddScoped<Contabilidade.Application.Imports.ProcessStatementImport>();
        s.AddScoped<Contabilidade.Application.Imports.CategorizeStatementItems>();
        s.AddScoped<ListGoals>();
        s.AddScoped<CreateGoal>();
        s.AddScoped<UpdateGoal>();
        s.AddScoped<ContributeToGoal>();
        s.AddScoped<DeleteGoal>();
        s.AddScoped<GoalCollection>();
        s.AddScoped<StartGoalCollection>();
        s.AddScoped<PauseGoalCollection>();
        s.AddScoped<GetReportTransactions>();
        s.AddScoped<ImportLegacyData>();
        return s;
    }
}
