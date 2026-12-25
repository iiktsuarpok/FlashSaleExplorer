using FlashSaleExplorer.Domain.Administration;
using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Infrastructure.Identity;
using FlashSaleExplorer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace FlashSaleExplorer.Api.Modules.Auth;

public sealed class AntiforgeryEndpointFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var antiforgery = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
        try
        {
            await antiforgery.ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.Problem(
                title: "Invalid or missing CSRF token.",
                detail: $"Include a valid '{AdminAuthConstants.CsrfHeaderName}' header obtained from GET /api/auth/csrf.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        return await next(context);
    }
}

public sealed record LoginRequest(string Email, string Password);
public sealed record CurrentUserResponse(string UserId, string Email, IReadOnlyList<string> Roles);

public static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/auth").WithTags("Auth");

        group.MapGet("/csrf", (HttpContext httpContext, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(httpContext);
            return Results.Ok(new { token = tokens.RequestToken });
        })
        .AllowAnonymous()
        .Produces(StatusCodes.Status200OK);

        group.MapPost("/login", async (
            LoginRequest request,
            HttpContext httpContext,
            SignInManager<ApplicationUser> signInManager,
            UserManager<ApplicationUser> userManager,
            AppDbContext db,
            IClock clock) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            {
                return Results.Problem(
                    title: "Invalid credentials.",
                    detail: "Email and password are required.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var user = await userManager.FindByEmailAsync(request.Email.Trim());
            if (user is null)
            {
                return Results.Problem(
                    title: "Authentication failed.",
                    detail: "Invalid email or password.",
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            var result = await signInManager.PasswordSignInAsync(
                user,
                request.Password,
                isPersistent: false,
                lockoutOnFailure: true);

            if (result.IsLockedOut)
            {
                return Results.Problem(
                    title: "Account locked.",
                    detail: "Too many failed sign-in attempts. Please try again later.",
                    statusCode: StatusCodes.Status423Locked);
            }

            if (!result.Succeeded)
            {
                return Results.Problem(
                    title: "Authentication failed.",
                    detail: "Invalid email or password.",
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            var roles = await userManager.GetRolesAsync(user);
            db.AuditLogs.Add(new AuditLog
            {
                ActorUserId = user.Id,
                ActorEmail = user.Email,
                Action = "AdminLogin",
                EntityType = "Administrator",
                EntityId = user.Id,
                CorrelationId = httpContext.Items[CorrelationIdMiddleware.HeaderName] as string,
                OccurredAtUtc = clock.UtcNow
            });
            await db.SaveChangesAsync();

            return Results.Ok(new CurrentUserResponse(user.Id, user.Email ?? string.Empty, roles.ToArray()));
        })
        .AllowAnonymous()
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces<CurrentUserResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status423Locked);

        group.MapPost("/logout", async (
            HttpContext httpContext,
            SignInManager<ApplicationUser> signInManager,
            UserManager<ApplicationUser> userManager,
            AppDbContext db,
            IClock clock) =>
        {
            var user = await userManager.GetUserAsync(httpContext.User);
            await signInManager.SignOutAsync();

            if (user is not null)
            {
                db.AuditLogs.Add(new AuditLog
                {
                    ActorUserId = user.Id,
                    ActorEmail = user.Email,
                    Action = "AdminLogout",
                    EntityType = "Administrator",
                    EntityId = user.Id,
                    CorrelationId = httpContext.Items[CorrelationIdMiddleware.HeaderName] as string,
                    OccurredAtUtc = clock.UtcNow
                });
                await db.SaveChangesAsync();
            }

            return Results.NoContent();
        })
        .RequireAuthorization(AdminAuthConstants.AdminPolicy)
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/me", async (HttpContext httpContext, UserManager<ApplicationUser> userManager) =>
        {
            var user = await userManager.GetUserAsync(httpContext.User);
            if (user is null)
            {
                return Results.Problem(
                    title: "Authentication required.",
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            var roles = await userManager.GetRolesAsync(user);
            return Results.Ok(new CurrentUserResponse(user.Id, user.Email ?? string.Empty, roles.ToArray()));
        })
        .RequireAuthorization(AdminAuthConstants.AdminPolicy)
        .Produces<CurrentUserResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        return group;
    }
}
