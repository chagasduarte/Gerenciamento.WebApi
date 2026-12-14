using Contabilidade.Application.Auth;
using Microsoft.Extensions.DependencyInjection;

namespace Contabilidade.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection s)
    {
        s.AddScoped<CompleteOAuthLogin>();
        s.AddScoped<GetCurrentUser>();
        s.AddScoped<CompleteRegistration>();
        return s;
    }
}
