using Inspecta.Application.Services;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Inspecta.Infrastructure.Data;

public sealed class BootstrapAdminSeeder(InspectaDbContext dbContext, IConfiguration configuration)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var email = configuration["BootstrapAdmin:Email"];
        var password = configuration["BootstrapAdmin:Password"];
        var fullName = configuration["BootstrapAdmin:FullName"];
        if (string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(password))
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(fullName))
        {
            throw new InvalidOperationException("Bootstrap admin requires Email, Password, and FullName settings together.");
        }

        UserManagementService.ValidatePassword(password);
        var normalizedEmail = email.Trim().ToLowerInvariant();
        // Only the very first start creates the platform owner: a renamed or removed owner is never re-created from the old settings.
        if (await dbContext.Users.IgnoreQueryFilters().AnyAsync(user => user.Email == normalizedEmail || user.Role == UserRole.Admin, cancellationToken))
        {
            return;
        }

        var user = AppUser.Create(normalizedEmail, fullName, UserRole.Admin);
        user.SetPasswordHash(new PasswordHasher<AppUser>().HashPassword(user, password));
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}