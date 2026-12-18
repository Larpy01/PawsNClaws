using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.Local.Models;

namespace PawsNClaws.IntegrationTests;

public sealed class InventoryAlertsTests(LocalAppFactory app) : IClassFixture<LocalAppFactory>
{
    [Fact]
    public async Task Receiving_history_paging_preserves_stock_ledger_filters()
    {
        var token = TestContext.Current.CancellationToken;
        await using var inventoryApp = new LocalAppFactory();
        var manager = await inventoryApp.CreateEmployeeAsync(LocalRoles.Manager);
        var receivedAt = new DateTime(2026, 12, 1, 1, 0, 0, DateTimeKind.Utc);

        await using (var scope = inventoryApp.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
            var product = new Product { SKU = "RECEIPT-PAGING", Name = "Paging shampoo" };
            var supplier = new InventorySupplier { Name = "Paging supplier", NormalizedName = "PAGING SUPPLIER" };
            db.AddRange(product, supplier);
            db.AddRange(Enumerable.Range(1, 11).Select(number => new StockReceipt
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                ActorId = manager.Id,
                SupplierId = supplier.Id,
                Supplier = supplier.Name,
                Reference = $"PAGING-RECEIPT-{number:00}",
                Delivered = 1,
                Accepted = 1,
                ReceivedAtUtc = receivedAt.AddMinutes(number)
            }));
            await db.SaveChangesAsync(token);
        }

        using var browser = inventoryApp.CreateBrowser();
        using var login = await LocalAppFactory.SignInAsync(browser, manager);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var ledgerFilters = new Dictionary<string, string?>
        {
            ["section"] = "ledger",
            ["movementPage"] = "2",
            ["ledgerSearch"] = "Paging shampoo",
            ["ledgerMovement"] = "StockIn",
            ["ledgerFrom"] = "2026-12-01",
            ["ledgerThrough"] = "2026-12-02",
            ["ledgerSort"] = "oldest"
        };
        var firstPath = QueryHelpers.AddQueryString("/Inventory", ledgerFilters);
        var firstPage = await browser.GetStringAsync(firstPath, token);
        for (var number = 2; number <= 11; number++)
            Assert.Contains($"PAGING-RECEIPT-{number:00}", firstPage);
        Assert.DoesNotContain("PAGING-RECEIPT-01", firstPage);
        Assert.DoesNotContain("Newer receipts", firstPage);

        var olderPath = ReceiptLink(firstPage, "Older receipts", "2");
        var secondPage = await browser.GetStringAsync(olderPath, token);
        Assert.Contains("PAGING-RECEIPT-01", secondPage);
        for (var number = 2; number <= 11; number++)
            Assert.DoesNotContain($"PAGING-RECEIPT-{number:00}", secondPage);
        Assert.DoesNotContain("Older receipts", secondPage);

        var newerPath = ReceiptLink(secondPage, "Newer receipts", "1");
        var resumed = await browser.GetStringAsync(newerPath, token);
        Assert.Contains("PAGING-RECEIPT-11", resumed);
        Assert.DoesNotContain("PAGING-RECEIPT-01", resumed);

        string ReceiptLink(string page, string label, string receiptPage)
        {
            var link = Regex.Match(page, $"""<a\b[^>]*href="([^"]+)"[^>]*>\s*{Regex.Escape(label)}\s*</a>""");
            Assert.True(link.Success, $"Expected the {label} paging link.");
            var path = WebUtility.HtmlDecode(link.Groups[1].Value);
            var uri = new Uri(browser.BaseAddress!, path);
            var query = QueryHelpers.ParseQuery(uri.Query);
            Assert.Equal(receiptPage, query["receiptPage"].ToString());
            foreach (var (key, value) in ledgerFilters)
                Assert.Equal(value, query[key].ToString());
            return path;
        }
    }

    [Fact]
    public async Task Managers_see_actionable_stock_and_expiry_alerts_and_receiving_clears_low_stock()
    {
        var token = TestContext.Current.CancellationToken;
        var manager = await app.CreateEmployeeAsync(LocalRoles.Manager);
        var staff = await app.CreateEmployeeAsync(LocalRoles.InventoryStaff);
        var today = PhilippineDateTime.Today;
        var low = new Product { SKU = "LOW-ONE", Name = "Alert shampoo" };
        var empty = new Product { SKU = "LOW-ZERO", Name = "Alert comb" };
        var deepShortage = new Product { SKU = "LOW-DEEP", Name = "Alert conditioner" };
        var healthy = new Product { SKU = "HEALTHY", Name = "Alert brush" };
        var inactive = new Product { SKU = "INACTIVE", Name = "Archived food", IsActive = false };
        var unconfigured = new Product { SKU = "NO-LEVEL", Name = "Unconfigured stock" };

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
            db.AddRange(low, empty, deepShortage, healthy, inactive, unconfigured,
                new InventoryStock { ProductId = low.Id, QuantityOnHand = 17, ReorderLevel = 5 },
                new InventoryStock { ProductId = empty.Id, ReorderLevel = 2 },
                new InventoryStock { ProductId = deepShortage.Id, QuantityOnHand = 7, ReorderLevel = 70 },
                new InventoryStock { ProductId = healthy.Id, QuantityOnHand = 6, ReorderLevel = 5 },
                new InventoryStock { ProductId = inactive.Id, QuantityOnHand = 1, ReorderLevel = 2 },
                new InventoryStock { ProductId = unconfigured.Id },
                new InventoryBatch { ProductId = low.Id, Lot = "LOT-TODAY", ExpiryDate = today, OnHand = 7, Quarantined = 2 },
                new InventoryBatch { ProductId = low.Id, Lot = "LOT-YESTERDAY", ExpiryDate = today.AddDays(-1), OnHand = 10 },
                new InventoryBatch { ProductId = deepShortage.Id, Lot = "LOT-DEEP", OnHand = 7 },
                new InventoryBatch { ProductId = inactive.Id, Lot = "LOT-ARCHIVED", ExpiryDate = today.AddDays(-2), OnHand = 1, Quarantined = 1 },
                new InventoryBatch { ProductId = healthy.Id, Lot = "LOT-DAY-30", ExpiryDate = today.AddDays(30), OnHand = 3 },
                new InventoryBatch { ProductId = healthy.Id, Lot = "LOT-DAY-31", ExpiryDate = today.AddDays(31), OnHand = 2 },
                new InventoryBatch { ProductId = healthy.Id, Lot = "LOT-NO-DATE", OnHand = 1 },
                new InventoryBatch { ProductId = empty.Id, Lot = "LOT-DEPLETED", ExpiryDate = today.AddDays(-1) });
            await db.SaveChangesAsync(token);
        }

        const string alertsUrl = "/Inventory/Alerts";
        using var managerClient = app.CreateBrowser();
        using var managerLogin = await LocalAppFactory.SignInAsync(managerClient, manager);
        Assert.Contains(alertsUrl, await managerClient.GetStringAsync("/Inventory", token));
        using var response = await managerClient.GetAsync(alertsUrl, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var html = await response.Content.ReadAsStringAsync(token);
        var lowStock = Section(html, "low-stock");
        Assert.Contains("Low stock (3)", lowStock);
        Assert.Contains(low.SKU, lowStock);
        Assert.Contains(empty.SKU, lowStock);
        Assert.Contains("No usable stock", lowStock);
        Assert.Contains("High priority", lowStock);
        Assert.True(lowStock.IndexOf(empty.SKU, StringComparison.Ordinal) < lowStock.IndexOf(deepShortage.SKU, StringComparison.Ordinal));
        Assert.True(lowStock.IndexOf(deepShortage.SKU, StringComparison.Ordinal) < lowStock.IndexOf(low.SKU, StringComparison.Ordinal));
        Assert.DoesNotContain(healthy.SKU, lowStock);
        Assert.DoesNotContain(inactive.SKU, lowStock);
        Assert.DoesNotContain(unconfigured.SKU, lowStock);
        Assert.Contains("LOT-YESTERDAY", Section(html, "expired"));
        Assert.Contains("LOT-ARCHIVED", Section(html, "expired"));
        Assert.Contains("LOT-TODAY", Section(html, "expiring"));
        Assert.Contains("LOT-DAY-30", Section(html, "expiring"));
        Assert.DoesNotContain("LOT-DAY-31", html);
        Assert.DoesNotContain("LOT-NO-DATE", html);
        Assert.DoesNotContain("LOT-DEPLETED", html);

        using var staffClient = app.CreateBrowser();
        using var staffLogin = await LocalAppFactory.SignInAsync(staffClient, staff);
        using var denied = await staffClient.GetAsync(alertsUrl, token);
        Assert.Contains("/Account/AccessDenied", denied.Headers.Location?.OriginalString);
        Assert.DoesNotContain(alertsUrl, await staffClient.GetStringAsync("/Inventory", token));

        using var receipt = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await LocalAppFactory.GetAntiforgeryTokenAsync(staffClient, "/Inventory"),
            ["OperationId"] = Guid.NewGuid().ToString(), ["ProductId"] = low.Id.ToString(),
            ["Supplier"] = "Alerts fixture", ["Lot"] = "ALERTS-RECEIPT", ["Delivered"] = "1", ["Accepted"] = "1"
        });
        using var received = await staffClient.PostAsync("/Inventory/Receive", receipt, token);
        Assert.Equal(HttpStatusCode.Redirect, received.StatusCode);
        var updated = await managerClient.GetStringAsync(alertsUrl, token);
        Assert.Contains("Low stock (2)", Section(updated, "low-stock"));
        Assert.DoesNotContain(low.SKU, Section(updated, "low-stock"));
        Assert.Contains("LOT-YESTERDAY", Section(updated, "expired"));
    }

    private static string Section(string page, string heading)
    {
        var start = page.IndexOf($"aria-labelledby=\"{heading}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, $"Missing {heading} section.");
        return page[start..page.IndexOf("</section>", start, StringComparison.Ordinal)];
    }
}
