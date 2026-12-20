using Contabilidade.Application.Abstractions;
using Contabilidade.Domain.Budgets;
using Contabilidade.Domain.Accounts;
using Contabilidade.Domain.Investments;
using Contabilidade.Domain.Goals;
using Contabilidade.Domain.Imports;
using Contabilidade.Infrastructure.Messaging;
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
        s.Configure<GoogleOAuthOptions>(config.GetSection(GoogleOAuthOptions.Section));

        var connection = config.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException(
                "Configure ConnectionStrings:Default com a conexão MySQL (ex.: Server=localhost;Port=3306;Database=contabilidade;User=contabilidade;Password=...).");
        s.AddDbContext<AppDbContext>(o => o.UseMySQL(connection));
        s.AddScoped<IUserRepository, UserRepository>();
        s.AddScoped<ICardRepository, CardRepository>();
        s.AddScoped<ICategoryRepository, CategoryRepository>();
        s.AddScoped<ITransactionRepository, TransactionRepository>();
        s.AddScoped<IBudgetRepository, BudgetRepository>();
        s.AddScoped<IBudgetTemplateRepository, BudgetTemplateRepository>();
        s.AddScoped<ILoanRepository, LoanRepository>();
        s.AddScoped<IGoalRepository, GoalRepository>();
        s.AddScoped<IAccountRepository, AccountRepository>();
        s.AddScoped<IInvestmentRepository, InvestmentRepository>();
        s.AddScoped<IImportJobRepository, ImportJobRepository>();

        // Importação de extrato: com RabbitMQ configurado vai para a fila e o consumidor grava; sem ele (dev), grava na hora.
        s.Configure<RabbitMqOptions>(config.GetSection(RabbitMqOptions.Section));
        if (config.GetSection(RabbitMqOptions.Section).Get<RabbitMqOptions>()?.Enabled == true)
        {
            s.AddSingleton<Application.Imports.IImportQueue, RabbitMqImportQueue>();
            s.AddHostedService<ImportQueueConsumer>();
        }
        else s.AddSingleton<Application.Imports.IImportQueue, InlineImportQueue>();

        s.Configure<Ai.AiOptions>(config.GetSection(Ai.AiOptions.Section));
        s.AddSingleton<Application.Imports.IPdfTextExtractor, Imports.PdfTextExtractor>();
        s.AddHttpClient<Application.Ai.IAiChat, Ai.OpenAiChat>(c => c.Timeout = TimeSpan.FromSeconds(120));

        s.AddSingleton<IClock, SystemClock>();
        s.AddSingleton<ITokenService, JwtTokenService>();
        s.AddHttpClient<GitHubOAuthProvider>();
        s.AddHttpClient<GoogleOAuthProvider>();
        s.AddTransient<IOAuthProvider>(sp => sp.GetRequiredService<GitHubOAuthProvider>());
        s.AddTransient<IOAuthProvider>(sp => sp.GetRequiredService<GoogleOAuthProvider>());
        s.AddScoped<IOAuthProviderFactory, OAuthProviderFactory>();
        return s;
    }
}
