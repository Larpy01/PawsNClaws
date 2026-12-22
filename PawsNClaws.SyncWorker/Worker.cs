using Microsoft.EntityFrameworkCore;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Features.Customers;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.Infastructure.Features.Administration;

namespace PawsNClaws.SyncWorker;

public sealed class Worker(IServiceScopeFactory scopes, ILogger<Worker> logger,
    RecoverySelectionPath? recoverySelection = null) : BackgroundService
{

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            await SyncOnceAsync(stoppingToken);
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task SyncOnceAsync(CancellationToken token)
    {
        if (recoverySelection is not null && RecoverySelection.Read(recoverySelection.Value) is { } staged)
        {
            logger.LogWarning("Website sync is paused: recovery database {Database} is staged or active.", staged.Database);
            return;
        }

        var succeeded = await RunCycleAsync("customer profiles", ReceiveCustomerProfilesAsync, token);
        succeeded &= await RunCycleAsync("booking inbox", ReceiveBookingsAsync, token);
        succeeded &= await RunCycleAsync("booking status", PublishBookingStatusAsync, token);
        succeeded &= await RunCycleAsync("pickup inbox", ReceiveOrdersAsync, token);
        succeeded &= await RunCycleAsync("pickup status", PublishOrderStatusAsync, token);
        succeeded &= await RunCycleAsync("catalog", PublishCatalogAsync, token);
        await RunCycleAsync("connectivity status", ct => SaveStatusAsync(succeeded, ct), token);
    }

    private async Task<bool> RunCycleAsync(string operation, Func<CancellationToken, Task> sync, CancellationToken token)
    {
        try
        {
            await sync(token);
            return true;
        }
        catch (Exception exception) when (exception is Microsoft.Data.SqlClient.SqlException or DbUpdateException)
        {
            logger.LogWarning("Website {Operation} sync failed ({ErrorType}). The next cycle will retry.",
                operation, exception.GetType().Name);
            return false;
        }
    }

    private async Task SaveStatusAsync(bool succeeded, CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var local = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var statuses = local.Set<WebsiteSyncStatus>();
        var status = await statuses.FindAsync([WebsiteSyncStatus.CurrentId], token);
        if (status is null)
        {
            status = new WebsiteSyncStatus();
            statuses.Add(status);
        }
        status.CheckedAtUtc = DateTime.UtcNow;
        status.Succeeded = succeeded;
        await local.SaveChangesAsync(token);
    }

    private async Task ReceiveCustomerProfilesAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var cloud = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        var local = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var pending = await cloud.Customers.Where(customer => customer.ShopProfileRevision != null &&
                customer.ShopProfileRevision != customer.PublishedShopProfileRevision && customer.DataDeletionRequestedAtUtc == null)
            .OrderBy(customer => customer.CreatedAtUtc).ThenBy(customer => customer.Id).Take(50).ToListAsync(token);
        if (pending.Count == 0) return;

        var ids = pending.Select(customer => customer.Id).ToArray();
        var emails = pending.Select(customer => customer.Email.ToUpperInvariant()).Distinct().ToArray();
        var phones = pending.Where(customer => customer.ShopPhone != null).Select(customer => customer.ShopPhone!).Distinct().ToArray();
        await using var transaction = await CustomerDuplicateProtection.BeginCustomerWriteAsync(local, token);
        var savedNames = await local.Set<CustomerRecord>().AsNoTracking()
            .Select(record => new CustomerName(record.FirstName, record.LastName)).ToListAsync(token);
        var nameKeys = savedNames.Select(name => CustomerDuplicateProtection.NameKey(name.FirstName, name.LastName)).ToHashSet();
        var records = await local.Set<CustomerRecord>().Where(record => ids.Contains(record.Id) ||
                (record.Email != null && emails.Contains(record.Email.ToUpper())) ||
                (record.Phone != null && phones.Contains(record.Phone)))
            .ToListAsync(token);
        var conflicts = 0;
        foreach (var customer in pending)
        {
            var match = records.SingleOrDefault(record => record.Id == customer.Id);
            var conflict = records.Any(record => record.Id != customer.Id &&
                (string.Equals(record.Email, customer.Email, StringComparison.OrdinalIgnoreCase) ||
                 (customer.ShopPhone != null && record.Phone == customer.ShopPhone)));
            // A shared name does not prove that the website profile belongs to an existing shop customer.
            if (conflict || match is null && !nameKeys.Add(CustomerDuplicateProtection.NameKey(customer.FirstName, customer.LastName)))
            {
                conflicts++;
            }
            else if (match is null)
            {
                match = new CustomerRecord
                {
                    Id = customer.Id, FirstName = customer.FirstName, LastName = customer.LastName,
                    Email = customer.Email, Phone = customer.ShopPhone, RecordConsent = true
                };
                local.Add(match);
                records.Add(match);
            }
            else if (match.RecordConsent && match.Phone is null && customer.ShopPhone != null &&
                string.Equals(match.Email, customer.Email, StringComparison.OrdinalIgnoreCase))
            {
                match.Phone = customer.ShopPhone;
                match.Version = Guid.NewGuid();
            }
            customer.PublishedShopProfileRevision = customer.ShopProfileRevision;
        }
        await local.SaveChangesAsync(token);
        if (transaction is not null) await transaction.CommitAsync(token);
        await cloud.SaveChangesAsync(token);
        if (conflicts > 0)
            logger.LogInformation("Skipped {Count} website profiles with matching shop name or contact details. Existing shop records were preserved.", conflicts);
    }

    private async Task ReceiveBookingsAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var cloud = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        var local = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var pending = await (from request in cloud.WebsiteGroomingRequests
                             join pet in cloud.WebsitePets on request.PetId equals pet.Id
                             join customer in cloud.Customers on request.CustomerId equals customer.Id
                             where request.DeliveredToShopAtUtc == null
                             orderby request.SubmittedAtUtc, request.Id
                             select new
                             {
                                 Request = request,
                                 Item = new WebsiteBookingInboxItem
                                 {
                                     Id = request.Id, CustomerName = customer.FirstName + " " + customer.LastName,
                                     PetName = pet.Name, PetSpecies = pet.Species, PetBreed = pet.Breed,
                                     Phone = request.Phone, PreferredDate = request.PreferredDate,
                                     Notes = request.Notes, SubmittedAtUtc = request.SubmittedAtUtc
                                 }
                             }).Take(50).ToListAsync(token);
        if (pending.Count == 0) return;

        var batchIds = pending.Select(row => row.Item.Id).ToArray();
        var importedIds = await local.WebsiteBookingInbox.Where(item => batchIds.Contains(item.Id))
            .Select(item => item.Id).ToListAsync(token);
        var alreadyImported = importedIds.ToHashSet();
        local.WebsiteBookingInbox.AddRange(pending.Where(row => !alreadyImported.Contains(row.Item.Id)).Select(row => row.Item));
        await local.SaveChangesAsync(token);

        // A failed cloud save is safe to retry because the inbox uses the original request ID.
        var delivered = DateTime.UtcNow;
        foreach (var row in pending) row.Request.DeliveredToShopAtUtc = delivered;
        await cloud.SaveChangesAsync(token);
    }

    private async Task PublishCatalogAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var local = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var cloud = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        var shopDate = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        var source = await local.Products.AsNoTracking()
            .Where(product => product.IsActive && product.IsSellable && product.IsVisibleOnline && product.Unit == "Each")
            .Select(product => new
            {
                Product = product,
                Usable = local.Set<InventoryBatch>()
                    .Where(batch => batch.ProductId == product.Id && batch.OnHand > batch.Quarantined &&
                        (batch.ExpiryDate == null || batch.ExpiryDate >= shopDate))
                    .Sum(batch => batch.OnHand - batch.Quarantined)
            })
            .Select(product => new WebsiteProduct
            {
                Id = product.Product.Id, Name = product.Product.Name, Price = product.Product.Price,
                Category = product.Product.Category, Description = product.Product.Description,
                AvailableQuantity = product.Usable >= int.MaxValue ? int.MaxValue : (int)product.Usable
            }).ToDictionaryAsync(product => product.Id, token);
        var published = await cloud.WebsiteProducts.ToListAsync(token);
        foreach (var existing in published)
        {
            if (source.Remove(existing.Id, out var current))
                cloud.Entry(existing).CurrentValues.SetValues(current);
            else
                cloud.WebsiteProducts.Remove(existing);
        }
        cloud.WebsiteProducts.AddRange(source.Values);
        await cloud.SaveChangesAsync(token);
    }

    private async Task PublishBookingStatusAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var local = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var cloud = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        var changed = await local.WebsiteBookingInbox
            .Where(item => item.DecisionRevision != null && item.DecisionRevision != item.PublishedRevision)
            .OrderBy(item => item.SubmittedAtUtc).ThenBy(item => item.Id).Take(50).ToListAsync(token);
        if (changed.Count == 0) return;
        var ids = changed.Select(item => item.Id).ToArray();
        var records = await cloud.WebsiteGroomingRequests.Where(item => ids.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, token);
        var pushEnabled = scope.ServiceProvider.GetService<OneSignalOptions>()?.Enabled == true;
        var subscribedCustomers = new HashSet<Guid>();
        if (pushEnabled)
        {
            var customerIds = records.Values.Select(request => request.CustomerId).Distinct().ToArray();
            subscribedCustomers = (await cloud.Customers
                .Where(customer => customerIds.Contains(customer.Id) && customer.BookingPushEnabledAtUtc != null &&
                    customer.DataDeletionRequestedAtUtc == null)
                .Select(customer => customer.Id).ToListAsync(token)).ToHashSet();
        }

        var now = DateTime.UtcNow;
        foreach (var item in changed)
        {
            if (!records.TryGetValue(item.Id, out var request) || item.DecisionRevision is not { } revision) continue;
            BookingPushOutbox.ApplyDecision(cloud, request, item, revision, now,
                subscribedCustomers.Contains(request.CustomerId));
            item.PublishedRevision = revision;
        }
        await cloud.SaveChangesAsync(token);
        await local.SaveChangesAsync(token);
    }

    private async Task ReceiveOrdersAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var cloud = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        var local = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var pending = await (from order in cloud.WebsiteOrders
                             join customer in cloud.Customers on order.CustomerId equals customer.Id
                             where order.DeliveredToShopAtUtc == null
                             orderby order.SubmittedAtUtc, order.Id
                             select new
                             {
                                 Order = order,
                                 Item = new WebsiteOrderInboxItem
                                 {
                                     Id = order.Id, CustomerName = customer.FirstName + " " + customer.LastName,
                                     Phone = order.Phone, ItemsJson = order.ItemsJson,
                                     Total = order.Total, SubmittedAtUtc = order.SubmittedAtUtc
                                 }
                             }).Take(50).ToListAsync(token);
        if (pending.Count == 0) return;
        var ids = pending.Select(row => row.Item.Id).ToArray();
        var importedIds = await local.WebsiteOrderInbox.Where(item => ids.Contains(item.Id))
            .Select(item => item.Id).ToListAsync(token);
        var alreadyImported = importedIds.ToHashSet();
        local.WebsiteOrderInbox.AddRange(pending.Where(row => !alreadyImported.Contains(row.Item.Id)).Select(row => row.Item));
        await local.SaveChangesAsync(token);
        var delivered = DateTime.UtcNow;
        foreach (var row in pending) row.Order.DeliveredToShopAtUtc = delivered;
        await cloud.SaveChangesAsync(token);
    }

    private async Task PublishOrderStatusAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var local = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var cloud = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        var changed = await local.WebsiteOrderInbox
            .Where(item => item.DecisionRevision != null && item.DecisionRevision != item.PublishedRevision)
            .OrderBy(item => item.SubmittedAtUtc).ThenBy(item => item.Id).Take(50).ToListAsync(token);
        if (changed.Count == 0) return;
        var ids = changed.Select(item => item.Id).ToArray();
        var records = await cloud.WebsiteOrders.Where(item => ids.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, token);
        foreach (var item in changed)
        {
            if (!records.TryGetValue(item.Id, out var order)) continue;
            if (item.Status is WebsiteOrderStatus.Completed or WebsiteOrderStatus.Refunded)
            {
                order.ItemsJson = item.ItemsJson;
                order.Total = item.Total;
            }
            order.Status = item.Status;
            order.DecisionNote = item.DecisionNote;
            item.PublishedRevision = item.DecisionRevision;
        }
        await cloud.SaveChangesAsync(token);
        await local.SaveChangesAsync(token);
    }
}
