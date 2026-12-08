using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Infastructure.Identity;
using PawsNClaws.Infastructure.Identity.Cloud;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Web.Models;
using PawsNClaws.Web.Services;

namespace PawsNClaws.Web;

internal static class QaCustomerProvisioning
{
    internal static async Task RunAsync(WebApplication app, string[] args)
    {
        QaProvisioning.EnsureQaDatabase(args, app.Configuration.GetConnectionString("CloudConnection"),
            "PAWSNCLAWS_QA_CLOUD_DATABASE");
        const string email = "qa-customer@example.test";
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var users = services.GetRequiredService<UserManager<CloudApplicationUser>>();
        var existing = await users.FindByEmailAsync(email);
        if (existing is null)
        {
            var portal = services.GetRequiredService<CustomerPortal>();
            QaProvisioning.EnsureSuccess(await portal.RegisterAsync(new RegisterForm
            {
                Email = email,
                FirstName = "QA",
                LastName = "Customer",
                Password = QaProvisioning.ReadPassword("PAWSNCLAWS_QA_CUSTOMER_PASSWORD"),
                IsAdult = true,
                AcceptTerms = true
            }));
        }
        else
        {
            var db = services.GetRequiredService<CloudDbContext>();
            if (!string.Equals(existing.UserName, email, StringComparison.OrdinalIgnoreCase) ||
                !await db.Customers.AnyAsync(customer => customer.Id == existing.CustomerId &&
                    customer.Email == email && customer.DataDeletionRequestedAtUtc == null))
                throw new InvalidOperationException("The existing QA customer account does not match its expected profile.");
        }

        Console.WriteLine("QA customer account is provisioned.");
    }
}
