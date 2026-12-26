using System.Text.Json.Serialization;
using FlashSaleExplorer.Api;
using FlashSaleExplorer.Api.Cli;
using FlashSaleExplorer.Api.Modules.Admin;
using FlashSaleExplorer.Api.Modules.Auth;
using FlashSaleExplorer.Api.Modules.FlashSales;
using FlashSaleExplorer.Api.Modules.Ingestion;
using FlashSaleExplorer.Api.Modules.Retailers;
using FlashSaleExplorer.Infrastructure.Ingestion;
using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Infrastructure.Identity;
using FlashSaleExplorer.Infrastructure.Persistence;
using FlashSaleExplorer.Infrastructure.Time;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var configuredConnection = builder.Configuration.GetConnectionString("DefaultConnection");
var connectionString = string.IsNullOrWhiteSpace(configuredConnection)
    || configuredConnection.Equals("Data Source=./data/flashsaleexplorer.db", StringComparison.OrdinalIgnoreCase)
    ? $"Data Source={AppDbContextFactory.ResolveDefaultDatabasePath(builder.Environment.ContentRootPath)}"
    : configuredConnection;

builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(connectionString));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 10;
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "fse_auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);

    options.Events.OnRedirectToLogin = async ctx =>
    {
        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await Results.Problem(
            title: "Authentication required.",
            statusCode: StatusCodes.Status401Unauthorized).ExecuteAsync(ctx.HttpContext);
    };

    options.Events.OnRedirectToAccessDenied = async ctx =>
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        await Results.Problem(
            title: "Access denied.",
            statusCode: StatusCodes.Status403Forbidden).ExecuteAsync(ctx.HttpContext);
    };
});

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AdminAuthConstants.AdminPolicy, policy =>
        policy.RequireRole(AdminAuthConstants.AdministratorRole));

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = AdminAuthConstants.CsrfHeaderName;
    options.Cookie.Name = "fse_csrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});

builder.Services.AddScoped<AdminBootstrapService>();
builder.Services.AddScoped<FileIngestionProcessor>();
builder.Services.AddScoped<IUrlFetcher, SafeUrlFetcher>();

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
        if (context.HttpContext.Items.TryGetValue(CorrelationIdMiddleware.HeaderName, out var correlationId)
            && correlationId is string cid)
        {
            context.ProblemDetails.Extensions["correlationId"] = cid;
        }
    };
});

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var app = builder.Build();

if (args.Length > 0 && args[0].Equals(AdminBootstrapCommand.CommandName, StringComparison.OrdinalIgnoreCase))
{
    Environment.ExitCode = await AdminBootstrapCommand.ExecuteAsync(app.Services, args);
    return;
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapAuthEndpoints();
app.MapRetailerEndpoints();
app.MapFlashSaleEndpoints();
app.MapIngestionEndpoints();
app.MapAdminEndpoints();

app.Run();

public partial class Program;
