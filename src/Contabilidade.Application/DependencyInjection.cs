using Contabilidade.Application.Auth;
using Contabilidade.Application.Cards;
using Contabilidade.Application.Categories;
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
        s.AddScoped<GetMonthSummary>();
        s.AddScoped<ListCategories>();
        s.AddScoped<CreateCategory>();
        s.AddScoped<UpdateCategory>();
        s.AddScoped<DeleteCategory>();
        s.AddScoped<CreateSubcategory>();
        s.AddScoped<UpdateSubcategory>();
        s.AddScoped<DeleteSubcategory>();
        s.AddScoped<ImportLegacyData>();
        return s;
    }
}
