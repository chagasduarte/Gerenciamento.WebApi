using Contabilidade.Application.Auth;
using Contabilidade.Application.Cards;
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
        s.AddScoped<ListCards>();
        s.AddScoped<CreateCard>();
        s.AddScoped<UpdateCard>();
        s.AddScoped<GetYearProjection>();
        s.AddScoped<GetInstallmentTimeline>();
        s.AddScoped<ImportLegacyData>();
        return s;
    }
}
