using FlashSaleExplorer.Domain.Administration;
using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FlashSaleExplorer.Infrastructure.Identity;

public sealed record AdminBootstrapResult(bool Succeeded, string Message, bool AlreadyExists = false);

public sealed class AdminBootstrapService(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IClock clock)
{
    public async Task<AdminBootstrapResult> CreateInitialAdminAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return new AdminBootstrapResult(false, "Email is required.");
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            return new AdminBootstrapResult(false, "Password is required.");
        }

        await db.Database.MigrateAsync(cancellationToken);

        if (!await roleManager.RoleExistsAsync(AdminAuthConstants.AdministratorRole))
        {
            var roleResult = await roleManager.CreateAsync(new IdentityRole(AdminAuthConstants.AdministratorRole));
            if (!roleResult.Succeeded)
            {
                return new AdminBootstrapResult(false, FormatErrors(roleResult));
            }
        }

        var existingAdmins = await userManager.GetUsersInRoleAsync(AdminAuthConstants.AdministratorRole);
        if (existingAdmins.Count > 0)
        {
            return new AdminBootstrapResult(
                false,
                "An administrator account already exists. Bootstrapping refuses to overwrite or duplicate it.",
                AlreadyExists: true);
        }

        var normalizedEmail = email.Trim();
        var now = clock.UtcNow;
        var user = new ApplicationUser
        {
            UserName = normalizedEmail,
            Email = normalizedEmail,
            EmailConfirmed = true,
            CreatedAtUtc = now
        };

        var createResult = await userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            return new AdminBootstrapResult(false, FormatErrors(createResult));
        }

        var addRoleResult = await userManager.AddToRoleAsync(user, AdminAuthConstants.AdministratorRole);
        if (!addRoleResult.Succeeded)
        {
            await userManager.DeleteAsync(user);
            return new AdminBootstrapResult(false, FormatErrors(addRoleResult));
        }

        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = user.Id,
            ActorEmail = user.Email,
            Action = "BootstrapAdmin",
            EntityType = "Administrator",
            EntityId = user.Id,
            OccurredAtUtc = now
        });
        await db.SaveChangesAsync(cancellationToken);

        return new AdminBootstrapResult(true, $"Administrator '{normalizedEmail}' created successfully.");
    }

    private static string FormatErrors(IdentityResult result) =>
        string.Join("; ", result.Errors.Select(e => e.Description));
}
