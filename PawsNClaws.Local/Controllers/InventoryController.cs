using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Application.Features.Inventory;
using PawsNClaws.Domain.Enums;
using PawsNClaws.Infastructure.Features.Inventory;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.Local.Models;
using PawsNClaws.Local.Models.Inventory;

namespace PawsNClaws.Local.Controllers;

[Authorize(Policy = Permissions.InventoryView)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class InventoryController(IInventoryService inventory, LocalDbContext db) : Controller
{
    private const int UploadRequestLimit = 27 * 1024 * 1024;

    [HttpGet]
    public async Task<IActionResult> Index(int requestPage = 1, int movementPage = 1, int receiptPage = 1,
        CancellationToken cancellationToken = default, string? ledgerSearch = null,
        InventoryMovementType? ledgerMovement = null, DateOnly? ledgerFrom = null, DateOnly? ledgerThrough = null,
        string? ledgerSort = null, string? section = null)
    {
        if (!ModelState.IsValid || !PhilippineDateTime.ValidFilterRange(ledgerFrom, ledgerThrough) || ledgerSearch?.Length > 100)
            return BadRequest("Review the stock ledger filters and date range.");
        var selected = section switch
        {
            "stock" => InventorySection.Stock,
            "receive" when InventoryAccess.Has(User, Permissions.InventoryReceive) => InventorySection.Receive,
            "adjust" => InventorySection.Adjust,
            "ledger" => InventorySection.Ledger,
            _ when requestPage > 1 => InventorySection.Adjust,
            _ when movementPage > 1 || receiptPage > 1 => InventorySection.Ledger,
            _ => InventorySection.Stock
        };
        ViewData["InventorySection"] = selected.ToString().ToLowerInvariant();
        return View(await inventory.GetOverviewAsync(User, requestPage, movementPage, receiptPage, cancellationToken,
            new(ledgerSearch?.Trim(), ledgerMovement, PhilippineDateTime.StartUtc(ledgerFrom),
                PhilippineDateTime.StartUtc(ledgerThrough?.AddDays(1)), ledgerSort), selected));
    }

    [HttpGet]
    [Authorize(Roles = LocalRoles.Admin + "," + LocalRoles.Manager)]
    public async Task<IActionResult> Alerts(CancellationToken cancellationToken) =>
        View(await inventory.GetAlertsAsync(User, cancellationToken));

    [HttpGet]
    [Authorize(Policy = Permissions.InventoryAdjust, Roles = LocalRoles.Admin + "," + LocalRoles.Manager)]
    public async Task<IActionResult> Catalog(Guid id, CancellationToken cancellationToken)
    {
        var settings = await inventory.GetCatalogAsync(User, id, cancellationToken);
        return settings is null ? NotFound() : View(new CatalogForm
        {
            ProductId = settings.ProductId, Unit = settings.Unit, Sellable = settings.Sellable,
            Consumable = settings.Consumable, TracksExpiry = settings.TracksExpiry, Online = settings.Online,
            Category = settings.Category, Barcode = settings.Barcode, Description = settings.Description,
            UnitCost = settings.UnitCost, ReorderLevel = settings.ReorderLevel
        });
    }

    [HttpPost]
    [Authorize(Policy = Permissions.InventoryAdjust, Roles = LocalRoles.Admin + "," + LocalRoles.Manager)]
    public async Task<IActionResult> Catalog(CatalogForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return View(form);
        try
        {
            await inventory.SetCatalogAsync(User, new(form.ProductId, form.Unit, form.Sellable, form.Consumable,
                form.TracksExpiry, form.Online, form.Category, form.Barcode, form.Description,
                form.UnitCost, form.ReorderLevel), cancellationToken);
            TempData["Success"] = "Inventory settings saved.";
            return RedirectToAction(nameof(Index));
        }
        catch (InventoryRuleException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(form);
        }
    }

    [HttpPost]
    [Authorize(Policy = Permissions.InventoryReceive)]
    [RequestSizeLimit(UploadRequestLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadRequestLimit)]
    public Task<IActionResult> Receive(ReceivingForm form, CancellationToken cancellationToken) =>
        ExecuteWithPhotosAsync("receive", form.Photos, uploads => inventory.ReceiveAsync(User,
            new(form.OperationId, form.ProductId, form.Supplier, form.Reference, form.Lot, form.ExpiryDate,
                form.Delivered, form.Accepted, form.Rejected, form.UnitCost, form.RejectionReason, form.InputUnit,
                form.SupplierInvoiceVat),
            uploads, cancellationToken));

    [HttpPost]
    [RequestSizeLimit(UploadRequestLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadRequestLimit)]
    public async Task<IActionResult> Post(MovementForm form, CancellationToken cancellationToken)
    {
        // Retail transactions are posted from the POS integration.
        if (form.Action is InventoryAction.Sale or InventoryAction.ReverseSale)
            return Forbid();
        var section = form.Action == InventoryAction.ReverseUsage ? "ledger" : "adjust";
        if (form.Action is InventoryAction.Dispose or InventoryAction.Approve)
        {
            if (!InventoryAccess.IsManagement(User) || !InventoryAccess.Has(User, Permissions.InventoryReview))
                return Forbid();
            var productId = form.ProductId;
            if (form.Action == InventoryAction.Approve)
                productId = (await inventory.GetRequestAsync(User, form.RequestId.GetValueOrDefault(), cancellationToken))?.ProductId
                    ?? Guid.Empty;
            var sku = await db.Products.Where(product => product.Id == productId).Select(product => product.SKU)
                .FirstOrDefaultAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(sku) || !DestructiveConfirmation.Matches(form.Confirmation, sku))
            {
                TempData["Error"] = "Type the selected product SKU to confirm permanent stock disposal.";
                return RedirectToAction(nameof(Index), new { section });
            }
        }
        return await ExecuteWithPhotosAsync(section, form.Photos, uploads => inventory.ExecuteAsync(User,
            new(form.OperationId, form.Action, form.ProductId, form.BatchId, form.RequestId, form.MovementId,
                form.Quantity, form.Category, form.Reason, form.InputUnit), uploads, cancellationToken));
    }

    [HttpGet]
    public async Task<IActionResult> RequestDetails(Guid id, CancellationToken cancellationToken)
    {
        var request = await inventory.GetRequestAsync(User, id, cancellationToken);
        return request is null ? NotFound() : View(request);
    }

    [HttpGet]
    public async Task<IActionResult> Evidence(string source, Guid id, CancellationToken cancellationToken)
    {
        var download = await inventory.OpenEvidenceAsync(User, source, id, cancellationToken);
        if (download is null)
            return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(download.Content, download.ContentType, download.Name);
    }

    private async Task<IActionResult> ExecuteWithPhotosAsync(string section, List<IFormFile> photos,
        Func<IReadOnlyList<EvidenceUpload>, Task> execute)
    {
        if (!ModelState.IsValid || photos.Count > 5)
        {
            TempData["Error"] = "Check the form values and the number of photos.";
            return RedirectToAction(nameof(Index), new { section });
        }

        var uploads = new List<EvidenceUpload>();
        try
        {
            foreach (var photo in photos)
                uploads.Add(new EvidenceUpload(photo.FileName, photo.OpenReadStream()));
            await execute(uploads);
            TempData["Success"] = "Inventory operation recorded.";
        }
        catch (InventoryRuleException exception)
        {
            TempData["Error"] = exception.Message;
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        finally
        {
            foreach (var upload in uploads)
                await upload.Content.DisposeAsync();
        }
        return RedirectToAction(nameof(Index), new { section });
    }
}
