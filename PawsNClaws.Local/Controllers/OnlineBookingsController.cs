using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Application;
using PawsNClaws.Application.Features.Customers;
using PawsNClaws.Application.Features.Grooming;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Features;
using PawsNClaws.Infastructure.Features.Customers;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.Local.Models;

namespace PawsNClaws.Local.Controllers;

[Authorize(Policy = Permissions.CustomerRecordsManage)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class OnlineBookingsController(LocalDbContext db, ICustomerRecords profiles, WorkspaceRecords records) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, CancellationToken token = default)
    {
        if (!ModelState.IsValid || page is < 1 or > 10_000) return BadRequest();
        ViewData["Page"] = page;
        var rows = await db.WebsiteBookingInbox.AsNoTracking()
            .OrderByDescending(request => request.SubmittedAtUtc).ThenByDescending(request => request.Id)
            .Skip((page - 1) * TablePagination.PageSize).Take(TablePagination.PageSize + 1).ToListAsync(token);
        return View(rows);
    }

    [HttpGet, Authorize(Policy = Permissions.GroomingCatalogManage)]
    public async Task<IActionResult> Confirm(Guid id, CancellationToken token)
    {
        var request = await db.WebsiteBookingInbox.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, token);
        return request is null ? NotFound() : View(await ConfirmPageAsync(request, token));
    }

    [HttpPost, Authorize(Policy = Permissions.GroomingCatalogManage)]
    public async Task<IActionResult> Confirm(Guid id, Guid appointmentId, CancellationToken token)
    {
        try
        {
            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token) : null;
            var request = await db.WebsiteBookingInbox.SingleOrDefaultAsync(item => item.Id == id, token);
            if (request is null) return NotFound();
            if (request.RequestCancelled)
                return ShowProfileNotice(id, "This online request has been cancelled.");
            if (request.AppointmentId == appointmentId && !request.AppointmentCancelled)
                return RedirectToAction(nameof(Index));
            var appointment = await Matches(request).SingleOrDefaultAsync(item => item.Id == appointmentId, token);
            if (!ModelState.IsValid || (request.AppointmentId.HasValue && !request.AppointmentCancelled) || appointment is null)
            {
                ModelState.AddModelError(string.Empty, "Choose an available appointment for this pet and mobile number.");
                return View(await ConfirmPageAsync(request, token));
            }
            request.AppointmentId = appointment.Id;
            request.AppointmentStartsAtUtc = appointment.StartsAtUtc;
            request.AppointmentCancelled = false;
            request.CancellationReason = null;
            request.DecisionRevision = Guid.NewGuid();
            await db.SaveChangesAsync(token);
            if (transaction is not null) await transaction.CommitAsync(token);
            TempData["WebsiteBookingNotice"] = "Appointment linked. The website will show it after the next sync.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception exception) when (exception is DbUpdateException or Microsoft.Data.SqlClient.SqlException { Number: 1205 or 1222 })
        {
            TempData["WebsiteBookingNotice"] = "The appointment changed. Review your selection and try again.";
            return RedirectToAction(nameof(Confirm), new { id });
        }
    }

    [HttpPost, Authorize(Policy = Permissions.GroomingCatalogManage)]
    public async Task<IActionResult> Cancel(Guid id, Guid? revision, string? reason,
        [FromServices] IGroomingAppointments appointments, CancellationToken token)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var employee)) return Forbid();
        var error = ModelState.IsValid
            ? await appointments.CancelWebsiteRequestAsync(id, revision, employee, reason, token)
            : "The request details are invalid. Review the current status and try again.";
        if (error is null)
            return ShowProfileNotice(id, "Request cancelled. The customer will see the reason after the next sync.");

        var request = await db.WebsiteBookingInbox.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, token);
        if (request is null) return NotFound();
        ViewData["CancellationError"] = error;
        return View(nameof(Confirm), await ConfirmPageAsync(request, token));
    }

    [HttpPost, Authorize(Policy = Permissions.GroomingCatalogManage)]
    public async Task<IActionResult> PrepareProfile(Guid id, Guid? ownerId, string? firstName, string? lastName,
        bool consent, CancellationToken token)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var employee)) return Forbid();
        firstName = firstName?.Trim();
        lastName = lastName?.Trim();
        try
        {
            await using var transaction = await CustomerDuplicateProtection.BeginCustomerWriteAsync(db, token);
            var request = await db.WebsiteBookingInbox.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, token);
            if (request is null) return NotFound();
            if (request.RequestCancelled)
                return ShowProfileNotice(id, "This online request has been cancelled.");
            if (!ModelState.IsValid || !consent || !InputFormats.IsPhone(request.Phone) ||
                request.PetSpecies is not ("Cat" or "Dog") ||
                (request.AppointmentId.HasValue && !request.AppointmentCancelled))
                return ShowProfileNotice(id, "Verify the customer and confirm their consent before saving a local profile.");
            if (await MatchingPets(request).AnyAsync(token))
                return ShowProfileNotice(id, "The matching local pet profile is already available.");

            var owners = Owners(request);
            if (ownerId.HasValue)
            {
                if (!await owners.AnyAsync(owner => owner.Id == ownerId, token))
                    return ShowProfileNotice(id, "Choose a verified local profile with the mobile number on the request.");
            }
            else
            {
                if (await owners.AnyAsync(token))
                    return ShowProfileNotice(id, "A local customer has this mobile number. Verify and select the correct customer.");
                if (firstName is not { Length: >= 1 and <= 100 } || lastName is not { Length: >= 1 and <= 100 })
                    return ShowProfileNotice(id, "Enter the customer's first and last names.");
                ownerId = await profiles.SaveCustomerAsync(null, new CustomerForm
                {
                    FirstName = firstName, LastName = lastName, Phone = request.Phone, RecordConsent = true
                }, employee, token);
            }

            if (!ownerId.HasValue)
                return ShowProfileNotice(id, "The profile could not be saved. Review the customer record and try again.");
            var petId = await profiles.SavePetAsync(ownerId.Value, null, new PetForm
            {
                Name = request.PetName, Species = request.PetSpecies, Breed = request.PetBreed
            }, employee, token);
            if (!petId.HasValue)
                return ShowProfileNotice(id, "The profile could not be saved. Review the customer record and try again.");
            if (transaction is not null) await transaction.CommitAsync(token);
            return ShowProfileNotice(id, "Local pet profile ready. Create or select a price estimate to schedule the visit.");
        }
        catch (DuplicateProfileException)
        {
            return ShowProfileNotice(id, "This customer or pet already has a local profile. Verify and select the existing record.");
        }
        catch (Exception exception) when (exception is ProfileConflictException or DbUpdateException or
            Microsoft.Data.SqlClient.SqlException { Number: 1205 or 1222 })
        {
            return ShowProfileNotice(id, "The customer profile changed. Review it and try again.");
        }
    }

    private IActionResult ShowProfileNotice(Guid id, string message)
    {
        TempData["WebsiteBookingNotice"] = message;
        return RedirectToAction(nameof(Confirm), new { id });
    }

    private async Task<WebsiteBookingConfirmation> ConfirmPageAsync(WebsiteBookingInboxItem request, CancellationToken token)
    {
        if (request.RequestCancelled || (request.AppointmentId.HasValue && !request.AppointmentCancelled))
            return new(request, [], [], [], []);
        var pets = await MatchingPets(request).Take(50).ToListAsync(token);
        var owners = pets.Count == 0 ? await Owners(request).OrderBy(owner => owner.LastName).ThenBy(owner => owner.Id)
            .Select(owner => new WebsiteBookingOwner(owner.Id, owner.FirstName + " " + owner.LastName)).Take(50).ToListAsync(token) : [];
        IReadOnlyList<AppointmentLookup> estimates = pets.Count == 0
            ? [] : await records.EstimatesAsync(pets.Select(pet => pet.Id).ToArray(), token);
        var appointments = await Matches(request).OrderBy(item => item.StartsAtUtc).ThenBy(item => item.Id).Take(50).ToListAsync(token);
        return new(request, appointments, owners, pets, estimates);
    }

    private IQueryable<CustomerRecord> Owners(WebsiteBookingInboxItem request) =>
        db.Set<CustomerRecord>().AsNoTracking().Where(owner => owner.Phone == request.Phone);

    internal IQueryable<WebsiteBookingPet> MatchingPets(WebsiteBookingInboxItem request) =>
        from pet in db.Set<PetRecord>().AsNoTracking()
        join owner in Owners(request) on pet.CustomerId equals owner.Id
        let ownerName = owner.FirstName + " " + owner.LastName
        where pet.Name == request.PetName && pet.Species == request.PetSpecies
        orderby ownerName, pet.Id
        select new WebsiteBookingPet(pet.Id, ownerName);

    private IQueryable<GroomingAppointment> Matches(WebsiteBookingInboxItem request) =>
        from appointment in db.Set<GroomingAppointment>().AsNoTracking()
        join pet in db.Set<PetRecord>() on appointment.PetId equals pet.Id
        join owner in db.Set<CustomerRecord>() on pet.CustomerId equals owner.Id
        where appointment.CancelledAtUtc == null && appointment.StartsAtUtc > DateTime.UtcNow &&
              owner.Phone == request.Phone && pet.Name == request.PetName && pet.Species == request.PetSpecies &&
              !db.WebsiteBookingInbox.Any(item => item.AppointmentId == appointment.Id)
        select appointment;
}
