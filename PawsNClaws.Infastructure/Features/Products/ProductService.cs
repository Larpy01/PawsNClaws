using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PawsNClaws.Application.Features.Products.DTOs;
using PawsNClaws.Application.Features.Products.Interfaces;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.Infastructure.Features.Products;

public sealed class ProductService : IProductService
{
    private readonly LocalDbContext _db;

    public ProductService(LocalDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<ProductDto>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await _db.Products
            .AsNoTracking()
            .OrderBy(p => p.Name)
            .ThenBy(p => p.SKU)
            .Select(p => new ProductDto(
                p.Id,
                p.SKU,
                p.Name,
                p.Price,
                p.IsActive,
                p.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<ProductDto?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await _db.Products
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new ProductDto(
                p.Id,
                p.SKU,
                p.Name,
                p.Price,
                p.IsActive,
                p.CreatedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<(bool Succeeded, IReadOnlyList<string> Errors)>
        CreateAsync(CreateProductRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sku = NormalizeSku(request.SKU);
        var name = CatalogText.NormalizeName(request.Name);
        var errors = ValidateProduct(sku, name, request.Price);
        if (errors.Count > 0)
            return (false, errors);

        var product = new Product
        {
            SKU = sku!,
            Name = name,
            Price = request.Price,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        try
        {
            await using var transaction = await BeginWriteAsync(cancellationToken);
            var duplicate = await DuplicateErrorAsync(product.Id, sku, name, cancellationToken);
            if (duplicate is not null)
                return (false, [duplicate]);

            _db.Products.Add(product);
            await _db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
            return (true, []);
        }
        catch (Exception exception) when (IsConflictingWrite(exception))
        {
            _db.Entry(product).State = EntityState.Detached;
            return (false, [WriteError(exception)]);
        }
    }

    public async Task<(bool Succeeded, IReadOnlyList<string> Errors)>
        UpdateAsync(UpdateProductRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sku = NormalizeSku(request.SKU);
        var name = CatalogText.NormalizeName(request.Name);
        var errors = ValidateProduct(sku, name, request.Price);
        if (errors.Count > 0)
            return (false, errors);

        Product? product = null;
        try
        {
            await using var transaction = await BeginWriteAsync(cancellationToken);
            product = await _db.Products.SingleOrDefaultAsync(p => p.Id == request.Id, cancellationToken);
            if (product is null)
                return (false, ["Product not found."]);

            var changeSku = sku != NormalizeSku(product.SKU);
            var changeName = name != CatalogText.NormalizeName(product.Name);
            if (changeSku || changeName)
            {
                var duplicate = await DuplicateErrorAsync(product.Id, changeSku ? sku : null,
                    changeName ? name : null, cancellationToken);
                if (duplicate is not null)
                    return (false, [duplicate]);
            }

            if (changeSku)
                product.SKU = sku!;
            if (changeName)
                product.Name = name;
            product.Price = request.Price;
            product.IsActive = request.IsActive;

            await _db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
            return (true, []);
        }
        catch (Exception exception) when (IsConflictingWrite(exception))
        {
            if (product is not null)
                _db.Entry(product).State = EntityState.Detached;
            return (false, [WriteError(exception)]);
        }
    }

    private async Task<IDbContextTransaction?> BeginWriteAsync(CancellationToken token) =>
        _db.Database.IsRelational() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token)
            : null;

    private async Task<string?> DuplicateErrorAsync(Guid productId, string? sku, string? name, CancellationToken token)
    {
        // Compare legacy text the same way as new input, independent of the database collation.
        var products = _db.Products.AsNoTracking().Where(p => p.Id != productId)
            .Select(p => new { p.SKU, p.Name }).AsAsyncEnumerable();
        var duplicateName = false;
        await foreach (var other in products.WithCancellation(token))
        {
            if (sku is not null && sku == NormalizeSku(other.SKU))
                return "The product SKU already exists.";
            if (name is not null && string.Equals(name, CatalogText.NormalizeName(other.Name), StringComparison.OrdinalIgnoreCase))
                duplicateName = true;
        }

        return duplicateName ? "The product name already exists." : null;
    }

    private static List<string> ValidateProduct(string? sku, string? name, decimal price)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(sku))
            errors.Add("SKU is required.");
        else if (sku.Length > 50)
            errors.Add("SKU cannot exceed 50 characters.");

        if (string.IsNullOrWhiteSpace(name))
            errors.Add("Product name is required.");
        else if (name.Length > 200)
            errors.Add("Product name cannot exceed 200 characters.");

        if (price < 0)
            errors.Add("Product price cannot be negative.");

        if (price > 9999999999999999.99m)
            errors.Add("Product price exceeds the supported range.");

        if (decimal.Round(price, 2) != price)
            errors.Add("Product price cannot exceed two decimal places.");

        return errors;
    }

    private static bool IsConflictingWrite(Exception exception) => SqlError(exception) is 2601 or 2627 or 1205 or 1222;

    private static string WriteError(Exception exception) => SqlError(exception) is 2601 or 2627
        ? "The product SKU or name already exists."
        : "Another product was saved at the same time. Reload the form and try again.";

    private static int? SqlError(Exception exception) =>
        (exception is DbUpdateException ? exception.InnerException : exception) is SqlException sql ? sql.Number : null;

    private static string? NormalizeSku(string? sku) => sku?.Trim().ToUpperInvariant();
}
