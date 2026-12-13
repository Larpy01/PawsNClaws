
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Cloud;

namespace PawsNClaws.Infastructure.Persistence.Cloud;

public class CloudDbContext
    : IdentityDbContext<
        CloudApplicationUser,
        IdentityRole<Guid>,
        Guid>
{
    public CloudDbContext(
        DbContextOptions<CloudDbContext> options)
        : base(options)
    {
    }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<WebsitePet> WebsitePets => Set<WebsitePet>();
    public DbSet<WebsiteGroomingRequest> WebsiteGroomingRequests => Set<WebsiteGroomingRequest>();
    public DbSet<WebsiteProduct> WebsiteProducts => Set<WebsiteProduct>();
    public DbSet<WebsiteOrder> WebsiteOrders => Set<WebsiteOrder>();
    public DbSet<WebsiteBookingPush> WebsiteBookingPushes => Set<WebsiteBookingPush>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<WebsitePet>(entity =>
        {
            entity.Property(pet => pet.Name).HasMaxLength(100);
            entity.Property(pet => pet.Species).HasMaxLength(10);
            entity.Property(pet => pet.Breed).HasMaxLength(100);
            entity.HasAlternateKey(pet => new { pet.CustomerId, pet.Id });
            entity.HasOne<Customer>().WithMany().HasForeignKey(pet => pet.CustomerId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<WebsiteGroomingRequest>(entity =>
        {
            entity.Property(request => request.Phone).HasMaxLength(11);
            entity.Property(request => request.Notes).HasMaxLength(500);
            entity.Property(request => request.CancellationReason).HasMaxLength(500);
            entity.Property(request => request.BookingPushRevision).IsConcurrencyToken();
            entity.HasIndex(request => new { request.CustomerId, request.SubmittedAtUtc });
            entity.HasIndex(request => new { request.DeliveredToShopAtUtc, request.SubmittedAtUtc, request.Id });
            entity.HasOne<WebsitePet>().WithMany().HasForeignKey(request => new { request.CustomerId, request.PetId })
                .HasPrincipalKey(pet => new { pet.CustomerId, pet.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<WebsiteBookingPush>(entity =>
        {
            entity.HasIndex(message => new { message.BookingId, message.DecisionRevision }).IsUnique();
            entity.HasIndex(message => new { message.FinishedAtUtc, message.NextAttemptUtc });
            entity.Property(message => message.Attempts).IsConcurrencyToken();
            entity.Property(message => message.FinishedAtUtc).IsConcurrencyToken();
            entity.HasOne<WebsiteGroomingRequest>().WithMany().HasForeignKey(message => message.BookingId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<WebsiteProduct>(entity =>
        {
            entity.Property(product => product.Id).ValueGeneratedNever();
            entity.Property(product => product.Name).HasMaxLength(200);
            entity.Property(product => product.Price).HasPrecision(18, 2);
            entity.Property(product => product.Category).HasMaxLength(100);
            entity.Property(product => product.Description).HasMaxLength(500);
            entity.HasIndex(product => new { product.Name, product.Id });
        });
        builder.Entity<WebsiteOrder>(entity =>
        {
            entity.Property(order => order.Id).ValueGeneratedNever();
            entity.Property(order => order.Phone).HasMaxLength(11);
            entity.Property(order => order.Total).HasPrecision(18, 2);
            entity.Property(order => order.DecisionNote).HasMaxLength(300);
            entity.HasIndex(order => new { order.CustomerId, order.SubmittedAtUtc, order.Id });
            entity.HasIndex(order => new { order.DeliveredToShopAtUtc, order.SubmittedAtUtc, order.Id });
            entity.HasOne<Customer>().WithMany().HasForeignKey(order => order.CustomerId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Customer>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.TermsVersion).HasMaxLength(20);
            entity.Property(c => c.ShopPhone).HasMaxLength(11);
            entity.Property(c => c.ShopProfileRevision).IsConcurrencyToken();

            entity.Property(c => c.FirstName)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(c => c.LastName)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(c => c.Email)
                .HasMaxLength(256)
                .IsRequired();

            entity.HasIndex(c => c.Email)
                .IsUnique();
        });

        builder.Entity<CloudApplicationUser>(entity =>
        {
            entity.HasOne<Customer>()
                .WithOne()
                .HasForeignKey<CloudApplicationUser>(
                    u => u.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(u => u.CustomerId)
                .IsUnique();
        });
    }
}
