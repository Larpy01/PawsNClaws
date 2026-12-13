using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.Infastructure.Features.Grooming;

internal static class GroomingCatalogWrite
{
    public static string Key(string? value) =>
        string.Join(" ", (value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    public static async Task<IDbContextTransaction?> BeginAsync(LocalDbContext db, string catalog, CancellationToken token)
    {
        if (!db.Database.IsRelational()) return null;

        var transaction = await db.Database.BeginTransactionAsync(token);
        try
        {
            if (db.Database.IsSqlServer())
            {
                var resource = "PawsNClaws:GroomingCatalog:" + catalog;
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DECLARE @result int;
                    EXEC @result = sys.sp_getapplock @Resource = {resource},
                        @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
                    IF @result < 0 THROW 51000, 'Could not lock the grooming catalog.', 1;
                    """, token);
            }

            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
