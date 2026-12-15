using Contabilidade.Application.Auth;
using Contabilidade.Application.Cards;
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
        return s;
    }
}
