using System.Text;
using Contabilidade.Api.Commands;
using Contabilidade.Api.Endpoints;
using Contabilidade.Application;
using Contabilidade.Infrastructure;
using Contabilidade.Infrastructure.Auth;
using Contabilidade.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var jwt = builder.Configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new();
if (jwt.Key.Length < 32)
    throw new InvalidOperationException(
        "Configure Jwt:Key com ao menos 32 caracteres (dotnet user-secrets set \"Jwt:Key\" \"...\").");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        // Sessão via cookie httpOnly (o token nunca fica acessível ao JS).
        o.Events = new JwtBearerEvents
        {
            OnMessageReceived = ctx =>
            {
                ctx.Token ??= ctx.Request.Cookies[AuthEndpoints.AccessCookie];
                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization();

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().MigrateAsync();

if (args.Length > 0 && args[0] == MigrateFromSqliteCommand.Name)
    return await MigrateFromSqliteCommand.RunAsync(app.Services, args[1..]);

if (args.Length > 0 && args[0] == LegacyImportCommand.Name)
    return await LegacyImportCommand.RunAsync(app.Services, args[1..]);

app.UseAuthentication();
app.UseAuthorization();
app.MapAuth();
app.MapCards();
app.MapCategories();
app.MapTransactions();
app.MapAi();
app.MapBudgets();
app.MapLoans();
app.MapGoals();
app.MapWealth();
app.MapInsights();
app.MapStatementImport();
app.MapReports();
app.MapDashboard();

app.Run();
return 0;
