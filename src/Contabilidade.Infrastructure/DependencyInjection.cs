using Contabilidade.Application.Abstractions;
using Contabilidade.Domain.Budgets;
using Contabilidade.Domain.Accounts;
using Contabilidade.Domain.Investments;
using Contabilidade.Domain.Goals;
using Contabilidade.Domain.Loans;
using Contabilidade.Domain.Cards;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;
using Contabilidade.Infrastructure.Auth;
using Contabilidade.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Contabilidade.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection s, IConfiguration config)
    {
        s.Configure<JwtOptions>(config.GetSection(JwtOptions.Section));
        s.Configure<GitHubOAuthOptions>(config.GetSection(GitHubOAuthOptions.Section));

        s.AddDbContext<AppDbContext>(o =>
            o.UseSqlite(config.GetConnectionString("Default") ?? "Data Source=contabilidade.db"));
        s.AddScoped<IUserRepository, UserRepository>();
        s.AddScoped<ICardRepository, CardRepository>();
        s.AddScoped<ICategoryRepository, CategoryRepository>();
        s.AddScoped<ITransactionRepository, TransactionRepository>();
        s.AddScoped<IBudgetRepository, BudgetRepository>();
        s.AddScoped<ILoanRepository, LoanRepository>();
        s.AddScoped<IGoalRepository, GoalRepository>();
        s.AddScoped<IAccountRepository, AccountRepository>();
        s.AddScoped<IInvestmentRepository, InvestmentRepository>();

        s.Configure<Ai.AiOptions>(config.GetSection(Ai.AiOptions.Section));
        s.AddSingleton<Application.Imports.IPdfTextExtractor, Imports.PdfTextExtractor>();
        s.AddHttpClient<Application.Ai.IAiChat, Ai.OpenAiChat>(c => c.Timeout = TimeSpan.FromSeconds(120));

        s.AddSingleton<IClock, SystemClock>();
        s.AddSingleton<ITokenService, JwtTokenService>();
        s.AddHttpClient<IOAuthProvider, GitHubOAuthProvider>();
        s.AddScoped<IOAuthProviderFactory, OAuthProviderFactory>();
        return s;
    }
}
