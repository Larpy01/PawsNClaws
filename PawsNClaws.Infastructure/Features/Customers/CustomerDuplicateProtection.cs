using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace PawsNClaws.Infastructure.Features.Customers;

public static class CustomerDuplicateProtection
{
    public static (string First, string Last) NameKey(string firstName, string lastName) =>
        (Normalize(firstName.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? ""),
            Normalize(lastName));

    public static string Normalize(string name) =>
        string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Normalize(NormalizationForm.FormC).ToUpperInvariant();

    public static async Task<bool> NameExistsAsync(IQueryable<CustomerName> candidates, (string First, string Last) key,
        CancellationToken token)
    {
        await foreach (var candidate in candidates.AsAsyncEnumerable().WithCancellation(token))
        {
            if (NameKey(candidate.FirstName, candidate.LastName) == key) return true;
        }

        return false;
    }

    public static async Task<bool> PetNameExistsAsync(IQueryable<string> candidates, string key, CancellationToken token)
    {
        await foreach (var candidate in candidates.AsAsyncEnumerable().WithCancellation(token))
        {
            if (Normalize(candidate) == key) return true;
        }

        return false;
    }

    public static Task<IDbContextTransaction?> BeginCustomerWriteAsync(DbContext db, CancellationToken token) =>
        BeginWriteAsync(db, "PawsNClaws.CustomerNames", token);

    public static Task<IDbContextTransaction?> BeginPetWriteAsync(DbContext db, Guid ownerId, CancellationToken token) =>
        BeginWriteAsync(db, $"PawsNClaws.PetNames.{ownerId:N}", token);

    private static async Task<IDbContextTransaction?> BeginWriteAsync(DbContext db, string resource, CancellationToken token)
    {
        if (!db.Database.IsRelational()) return null;
        var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token) : null;

        try
        {
            if (db.Database.IsSqlServer())
            {
                // Serialize this check and write across application instances, including customer profile sync.
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DECLARE @lockResult int;
                    EXEC @lockResult = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive',
                        @LockOwner = 'Transaction', @LockTimeout = 10000;
                    IF @lockResult < 0 THROW 52215, 'Could not lock the profile for saving.', 1;
                    """, token);
            }

            return transaction;
        }
        catch
        {
            if (transaction is not null) await transaction.DisposeAsync();
            throw;
        }
    }
}

public sealed record CustomerName(string FirstName, string LastName);
