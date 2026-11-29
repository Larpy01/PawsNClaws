using Microsoft.EntityFrameworkCore;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.SyncWorker;

public sealed class Worker(IServiceScopeFactory scopes, ILogger<Worker> logger) : BackgroundService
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
        await RunCycleAsync("booking inbox", ReceiveBookingsAsync, token);
        await RunCycleAsync("booking status", PublishBookingStatusAsync, token);
        await RunCycleAsync("pickup inbox", ReceiveOrdersAsync, token);
        await RunCycleAsync("pickup status", PublishOrderStatusAsync, token);
        await RunCycleAsync("catalog", PublishCatalogAsync, token);
    }

    private async Task RunCycleAsync(string operation, Func<CancellationToken, Task> sync, CancellationToken token)
    {
        try
        {
            await sync(token);
        }
        catch (Exception exception) when (exception is Microsoft.Data.SqlClient.SqlException or DbUpdateException)
        {
            logger.LogWarning("Website {Operation} sync failed ({ErrorType}). The next cycle will retry.",
                operation, exception.GetType().Name);
        }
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
                AvailableQuantity = product.Usable >= 99 ? 99 : (int)product.Usable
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
        foreach (var item in changed)
        {
            if (!records.TryGetValue(item.Id, out var request)) continue;
            request.AppointmentStartsAtUtc = item.AppointmentStartsAtUtc;
            request.AppointmentCancelled = item.AppointmentCancelled;
            item.PublishedRevision = item.DecisionRevision;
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
            order.Status = item.Status;
            order.DecisionNote = item.DecisionNote;
            item.PublishedRevision = item.DecisionRevision;
        }
        await cloud.SaveChangesAsync(token);
        await local.SaveChangesAsync(token);
    }
}
