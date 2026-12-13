using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Features.Customers;
using PawsNClaws.Infastructure.Identity.Cloud;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Web.Models;
using DuplicateProfileException = PawsNClaws.Application.Features.Customers.DuplicateProfileException;

namespace PawsNClaws.Web.Services;

public sealed class CustomerPortal(CloudDbContext db, UserManager<CloudApplicationUser> users)
{
    public const string TermsVersion = "2026-12-02";

    public Task<Guid?> CustomerIdAsync(ClaimsPrincipal principal, CancellationToken token) =>
        Guid.TryParse(users.GetUserId(principal), out var id)
            ? db.Users.Where(user => user.Id == id).Select(user => user.CustomerId).SingleOrDefaultAsync(token)
            : Task.FromResult<Guid?>(null);

    public async Task<IdentityResult> RegisterAsync(RegisterForm input, CancellationToken token = default)
    {
        await using var transaction = await CustomerDuplicateProtection.BeginCustomerWriteAsync(db, token);
        var email = input.Email.Trim().ToLowerInvariant();
        var normalizedEmail = email.ToUpperInvariant();
        if (await db.Customers.AnyAsync(customer => customer.Email.ToUpper() == normalizedEmail, token))
            return DuplicateEmail();

        var key = CustomerDuplicateProtection.NameKey(input.FirstName, input.LastName);
        if (await CustomerDuplicateProtection.NameExistsAsync(db.Customers.AsNoTracking()
                .Select(customer => new CustomerName(customer.FirstName, customer.LastName)), key, token))
            return IdentityResult.Failed(new IdentityError
            {
                Code = "DuplicateCustomerName",
                Description = "Unable to register with these details. If you already have an account, sign in or contact the shop."
            });
        var customer = new Customer
        {
            FirstName = input.FirstName.Trim(),
            LastName = input.LastName.Trim(),
            Email = email,
            TermsAcceptedAtUtc = DateTime.UtcNow,
            TermsVersion = TermsVersion
        };
        SetShopProfile(customer, input.ShopProfile);
        var user = new CloudApplicationUser { UserName = email, Email = email, CustomerId = customer.Id };
        db.Customers.Add(customer);
        try
        {
            var result = await users.CreateAsync(user, input.Password);
            if (!result.Succeeded) db.Entry(customer).State = EntityState.Detached;
            else if (transaction is not null) await transaction.CommitAsync(token);
            return result;
        }
        catch (DbUpdateException exception) when (exception.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            db.ChangeTracker.Clear();
            return DuplicateEmail();
        }
    }

    private static IdentityResult DuplicateEmail() => IdentityResult.Failed(new IdentityError
    {
        Code = "DuplicateEmail",
        Description = "This email cannot be used to create an account. If you already registered, sign in."
    });

    public async Task<PortalPage> GetPageAsync(Guid customerId, CancellationToken token)
    {
        var profile = await db.Customers.Where(customer => customer.Id == customerId)
            .Select(customer => new { customer.FirstName, customer.DataDeletionRequestedAtUtc, customer.ShopPhone,
                customer.ShopProfileRevision, customer.BookingPushEnabledAtUtc }).SingleAsync(token);
        var requests = await (from request in db.WebsiteGroomingRequests.AsNoTracking()
                              join pet in db.WebsitePets on request.PetId equals pet.Id
                              where request.CustomerId == customerId
                              orderby request.SubmittedAtUtc descending, request.Id
                              select new BookingSummary(pet.Name, request.PreferredDate, request.DeliveredToShopAtUtc != null,
                                  request.AppointmentStartsAtUtc, request.AppointmentCancelled,
                                  request.RequestCancelled, request.CancellationReason))
            .Take(30).ToListAsync(token);
        var orders = await db.WebsiteOrders.AsNoTracking().Where(order => order.CustomerId == customerId)
            .OrderByDescending(order => order.SubmittedAtUtc).ThenByDescending(order => order.Id).Take(30).ToListAsync(token);
        return new PortalPage(profile.FirstName, await PetsAsync(customerId, token), requests, orders,
            profile.DataDeletionRequestedAtUtc, new ShopProfileForm
            {
                Phone = profile.ShopPhone,
                ShareWithShop = profile.ShopProfileRevision.HasValue
            }, profile.BookingPushEnabledAtUtc.HasValue);
    }

    public async Task<bool> SaveShopProfileAsync(Guid customerId, ShopProfileForm input, CancellationToken token)
    {
        var customer = await db.Customers.SingleAsync(item => item.Id == customerId, token);
        if (customer.DataDeletionRequestedAtUtc.HasValue) return false;
        SetShopProfile(customer, input);
        try
        {
            await db.SaveChangesAsync(token);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    private static void SetShopProfile(Customer customer, ShopProfileForm input)
    {
        customer.ShopPhone = input.ShareWithShop ? input.Phone : null;
        customer.ShopProfileRevision = input.ShareWithShop ? Guid.NewGuid() : null;
    }

    public Task RequestDataDeletionAsync(Guid customerId, CancellationToken token) =>
        db.Customers.Where(customer => customer.Id == customerId && customer.DataDeletionRequestedAtUtc == null)
            .ExecuteUpdateAsync(update => update
                .SetProperty(customer => customer.DataDeletionRequestedAtUtc, (DateTime?)DateTime.UtcNow)
                .SetProperty(customer => customer.BookingPushEnabledAtUtc, (DateTime?)null), token);

    public async Task<IReadOnlyList<WebsitePet>> PetsAsync(Guid customerId, CancellationToken token) =>
        await db.WebsitePets.AsNoTracking().Where(pet => pet.CustomerId == customerId)
            .OrderBy(pet => pet.Name).ThenBy(pet => pet.Id).ToListAsync(token);

    public Task<WebsitePet?> FindPetAsync(Guid customerId, Guid id, CancellationToken token) =>
        db.WebsitePets.SingleOrDefaultAsync(pet => pet.CustomerId == customerId && pet.Id == id, token);

    public async Task<bool> SavePetAsync(Guid customerId, Guid? petId, PetForm input, CancellationToken token)
    {
        await using var transaction = await CustomerDuplicateProtection.BeginPetWriteAsync(db, customerId, token);
        var pet = petId.HasValue ? await FindPetAsync(customerId, petId.Value, token) : null;
        if (petId.HasValue && pet is null) return false;

        var key = CustomerDuplicateProtection.Normalize(input.Name);
        if ((pet is null || CustomerDuplicateProtection.Normalize(pet.Name) != key)
            && await CustomerDuplicateProtection.PetNameExistsAsync(db.WebsitePets.AsNoTracking()
                .Where(existing => existing.CustomerId == customerId && existing.Id != petId)
                .Select(existing => existing.Name), key, token))
            throw new DuplicateProfileException();

        if (pet is null)
        {
            pet = new WebsitePet { CustomerId = customerId };
            db.WebsitePets.Add(pet);
        }
        pet.Name = input.Name.Trim();
        pet.Species = input.Species;
        pet.Breed = input.Breed?.Trim();
        await db.SaveChangesAsync(token);
        if (transaction is not null) await transaction.CommitAsync(token);
        return true;
    }

    public async Task SubmitAsync(Guid customerId, BookingForm input, CancellationToken token)
    {
        var id = SubmissionKey(customerId, input.SubmissionId!.Value);
        if (await RequestExistsAsync(id, customerId, token)) return;
        var request = new WebsiteGroomingRequest
        {
            Id = id,
            CustomerId = customerId,
            PetId = input.PetId!.Value,
            PreferredDate = input.PreferredDate!.Value,
            Phone = input.Phone,
            Notes = input.Notes?.Trim()
        };
        db.WebsiteGroomingRequests.Add(request);
        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException exception) when (exception.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            db.Entry(request).State = EntityState.Detached;
            if (!await RequestExistsAsync(id, customerId, token)) throw;
        }
    }

    private Task<bool> RequestExistsAsync(Guid id, Guid customerId, CancellationToken token) =>
        db.WebsiteGroomingRequests.AnyAsync(request => request.Id == id && request.CustomerId == customerId, token);

    internal static Guid SubmissionKey(Guid customerId, Guid submissionId)
    {
        Span<byte> bytes = stackalloc byte[32];
        customerId.TryWriteBytes(bytes[..16]);
        submissionId.TryWriteBytes(bytes[16..]);
        return new Guid(SHA256.HashData(bytes).AsSpan(0, 16));
    }
}
