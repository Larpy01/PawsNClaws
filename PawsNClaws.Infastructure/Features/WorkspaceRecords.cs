using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Application.Features.Grooming;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.Infastructure.Features;

public sealed record PetLookup(Guid Id, string Name, Guid OwnerId, string Owner);
public sealed record AppointmentLookup(Guid PetId, Guid EstimateId, int Version, string Services, DateTime CreatedAtUtc, decimal Total);

public sealed class WorkspaceRecords(LocalDbContext db)
{
    public Task<List<PetLookup>> PetsAsync(string query, CancellationToken token) =>
        (from pet in db.Set<PetRecord>().AsNoTracking()
         join owner in db.Set<CustomerRecord>() on pet.CustomerId equals owner.Id
         let name = owner.FirstName + " " + owner.LastName
         where pet.Name.Contains(query) || name.Contains(query) || (owner.Phone != null && owner.Phone.Contains(query))
         orderby pet.Name, name, pet.Id
         select new PetLookup(pet.Id, pet.Name, owner.Id, name)).Take(8).ToListAsync(token);

    public async Task<IReadOnlyList<AppointmentLookup>> EstimatesAsync(Guid[] pets, CancellationToken token)
    {
        var rows = await (from estimate in db.Set<GroomingQuote>().AsNoTracking()
               join revision in db.Set<GroomingQuoteRevision>().AsNoTracking()
                   on new { Id = estimate.Id, Number = estimate.LatestRevision }
                   equals new { Id = revision.QuoteId, revision.Number }
               where pets.Contains(estimate.PetId) &&
                     !db.Set<GroomingAppointment>().Any(x => x.EstimateId == estimate.Id && x.CancelledAtUtc == null) &&
                     !db.Set<GroomingVisit>().Any(x => x.EstimateId == estimate.Id)
               orderby revision.CreatedAtUtc descending, estimate.Id
               select new { estimate.PetId, estimate.Id, revision.Number, revision.CreatedAtUtc, revision.Snapshot })
               .Take(40).ToListAsync(token);
        return rows.Select(row =>
        {
            var snapshot = JsonSerializer.Deserialize<QuoteSnapshot>(row.Snapshot)!;
            return new AppointmentLookup(row.PetId, row.Id, row.Number,
                string.Join(", ", snapshot.Lines.Select(line => line.Name)), row.CreatedAtUtc, snapshot.Total);
        }).ToArray();
    }

    public async Task<List<(Guid Id, string Name)>> CustomersAsync(string query, CancellationToken token) =>
        (await db.Set<CustomerRecord>().AsNoTracking()
            .Where(x => (x.FirstName + " " + x.LastName).Contains(query) || (x.Phone != null && x.Phone.Contains(query)) ||
                (x.Email != null && x.Email.Contains(query)))
            .OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ThenBy(x => x.Id).Take(5)
            .Select(x => new { x.Id, Name = x.FirstName + " " + x.LastName }).ToListAsync(token))
        .Select(x => (x.Id, x.Name)).ToList();

    public Task<List<Product>> ProductsAsync(string query, CancellationToken token) =>
        db.Products.AsNoTracking().Where(x => x.Name.Contains(query) || x.SKU.Contains(query))
            .OrderBy(x => x.Name).ThenBy(x => x.Id).Take(5).ToListAsync(token);

    public Task<List<Guid>> SalesAsync(string query, CancellationToken token)
    {
        var reference = query.ToLowerInvariant();
        return db.Set<RetailSale>().AsNoTracking().Where(x => x.Id.ToString().StartsWith(reference) || x.OnlinePaymentReference == query)
            .OrderByDescending(x => x.RecordedAtUtc).ThenBy(x => x.Id).Take(5).Select(x => x.Id).ToListAsync(token);
    }
}
