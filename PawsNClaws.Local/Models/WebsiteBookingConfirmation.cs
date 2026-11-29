using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Features;

namespace PawsNClaws.Local.Models;

public sealed record WebsiteBookingOwner(Guid Id, string Name);
public sealed record WebsiteBookingPet(Guid Id, string Owner);
public sealed record WebsiteBookingConfirmation(WebsiteBookingInboxItem Request,
    IReadOnlyList<GroomingAppointment> Appointments, IReadOnlyList<WebsiteBookingOwner> Owners,
    IReadOnlyList<WebsiteBookingPet> Pets, IReadOnlyList<AppointmentLookup> Estimates);
