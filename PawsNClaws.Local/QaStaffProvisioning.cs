using Microsoft.AspNetCore.Identity;
using PawsNClaws.Infastructure.Identity;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.Local;

internal static class QaStaffProvisioning
{
    internal static async Task RunAsync(WebApplication app, string[] args)
    {
        QaProvisioning.EnsureQaDatabase(args, app.Configuration.GetConnectionString("LocalConnection"),
            "PAWSNCLAWS_QA_LOCAL_DATABASE");
        var accounts = new[]
        {
            (Role: LocalRoles.Manager, Email: "qa-manager@example.test", Secret: "PAWSNCLAWS_QA_MANAGER_PASSWORD"),
            (Role: LocalRoles.Cashier, Email: "qa-cashier@example.test", Secret: "PAWSNCLAWS_QA_CASHIER_PASSWORD"),
            (Role: LocalRoles.SuperAdmin, Email: "qa-superadmin@example.test", Secret: "PAWSNCLAWS_QA_SUPERADMIN_PASSWORD")
        };

        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var users = services.GetRequiredService<UserManager<LocalApplicationUser>>();
        var db = services.GetRequiredService<LocalDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        foreach (var account in accounts)
        {
            var user = await users.FindByEmailAsync(account.Email);
            if (user is not null)
            {
                var roles = await users.GetRolesAsync(user);
                if (!user.IsActive || roles.Count != 1 || roles[0] != account.Role ||
                    !string.Equals(user.UserName, account.Email, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"The existing QA {account.Role} account does not match its expected identity.");

                continue;
            }

            var password = QaProvisioning.ReadPassword(account.Secret);
            user = new LocalApplicationUser
            {
                UserName = account.Email,
                Email = account.Email,
                EmailConfirmed = true,
                FirstName = "QA",
                LastName = account.Role,
                IsActive = true
            };
            QaProvisioning.EnsureSuccess(await users.CreateAsync(user, password));
            QaProvisioning.EnsureSuccess(await users.AddToRoleAsync(user, account.Role));
        }

        await transaction.CommitAsync();
        Console.WriteLine("QA staff accounts are provisioned.");
    }
}
