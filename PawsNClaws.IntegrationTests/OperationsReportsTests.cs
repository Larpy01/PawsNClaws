using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using PdfSharp.Pdf.IO;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Domain.Enums;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.IntegrationTests;

public sealed class OperationsReportsTests(LocalAppFactory app) : IClassFixture<LocalAppFactory>
{
    [Fact]
    public async Task Reports_show_the_selected_graph_and_table_and_export_only_the_selected_metrics()
    {
        var token = TestContext.Current.CancellationToken;
        var manager = await app.CreateEmployeeAsync(LocalRoles.Manager);
        using var browser = app.CreateBrowser();
        using var signIn = await LocalAppFactory.SignInAsync(browser, manager);
        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);

        const string reports = "/Reports/Operations";
        var form = await browser.GetStringAsync(reports, token);
        Assert.Contains("id=\"report-type\"", form);
        Assert.Contains("id=\"report-from\"", form);
        Assert.Contains("id=\"report-to\"", form);
        Assert.DoesNotContain("operations-bars", form);
        Assert.DoesNotContain("Download PDF", form);

        const string selection = "?reportType=RetailPayments&from=2026-11-01&to=2026-11-02";
        var results = WebUtility.HtmlDecode(await browser.GetStringAsync(reports + selection, token));
        var chart = results.IndexOf("class=\"workspace-panel operations-bars", StringComparison.Ordinal);
        var table = results.IndexOf("aria-label=\"Retail sales and refunds by payment method\"", StringComparison.Ordinal);
        Assert.True(chart >= 0 && table > chart);
        Assert.InRange(results.IndexOf("Net retail by payment method", StringComparison.Ordinal), chart, table);
        Assert.DoesNotContain("Grooming bills and payments", results);
        Assert.DoesNotContain("Appointments and walk-ins", results);
        Assert.DoesNotContain("aria-label=\"Shop activity\"", results);
        Assert.DoesNotContain("aria-label=\"Sales, payments, and drawer variances\"", results);
        Assert.Contains("Download PDF", results);
        var emptyChart = await browser.GetStringAsync(reports + "?reportType=RetailPayments&from=2026-10-01&to=2026-10-02", token);
        Assert.Contains("No activity recorded in this date range.", emptyChart);

        using var export = await browser.GetAsync(reports + "/Export" + selection, token);
        export.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", export.Content.Headers.ContentType?.MediaType);
        var bytes = await export.Content.ReadAsByteArrayAsync(token);
        using var pdf = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);
        Assert.Equal(1, pdf.PageCount);
        var text = Encoding.Latin1.GetString(pdf.Pages[0].Contents.CreateSingleContent().Stream.UnfilteredValue);
        Assert.Contains("2026-11-01 to 2026-11-02", text);
        Assert.Contains("Retail sales and refunds by payment method", text);
        Assert.Contains("Net online retail", text);
        Assert.DoesNotContain("Shop activity", text);
        Assert.DoesNotContain("Cash and online payment activity", text);
        Assert.DoesNotContain("Net retail by payment method", text);

        using var illustratedExport = await browser.GetAsync(reports + "/Export" + selection + "&includeCharts=true", token);
        illustratedExport.EnsureSuccessStatusCode();
        Assert.Equal("operations-2026-11-01-to-2026-11-02-with-graphs.pdf",
            illustratedExport.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        var illustratedBytes = await illustratedExport.Content.ReadAsByteArrayAsync(token);
        using var illustratedPdf = PdfReader.Open(new MemoryStream(illustratedBytes), PdfDocumentOpenMode.Import);
        Assert.Equal(2, illustratedPdf.PageCount);
        var charts = Encoding.Latin1.GetString(illustratedPdf.Pages[1].Contents.CreateSingleContent().Stream.UnfilteredValue);
        Assert.Contains("Cash and online payment activity", charts);
        Assert.Contains("Net retail by payment method", charts);
        Assert.DoesNotContain("Grooming bills and payments", charts);
        Assert.DoesNotContain("Appointments and walk-ins", charts);

        using var reversed = await browser.GetAsync(reports + "?reportType=RetailPayments&from=2026-11-02&to=2026-11-01", token);
        Assert.Equal(HttpStatusCode.BadRequest, reversed.StatusCode);
        using var missingType = await browser.GetAsync(reports + "?from=2026-11-01&to=2026-11-02", token);
        Assert.Equal(HttpStatusCode.BadRequest, missingType.StatusCode);
    }

    [Fact]
    public async Task Reports_use_Philippine_boundaries_and_reconcile_historical_balances()
    {
        var token = TestContext.Current.CancellationToken;
        var manager = await app.CreateEmployeeAsync(LocalRoles.Manager);
        var admin = await app.CreateEmployeeAsync(LocalRoles.Admin);
        var cashier = await app.CreateEmployeeAsync(LocalRoles.Cashier);

        // Midnight on November 1 in Manila and the exclusive next-day cutoff.
        var start = new DateTime(2026, 10, 31, 16, 0, 0, DateTimeKind.Utc);
        var end = start.AddDays(1);
        var oldBill = new GroomingBill { VisitId = Guid.NewGuid(), IssuedAtUtc = start.AddHours(-4), Total = 300m, HomeDepositAmount = 50m };
        var newBill = new GroomingBill { VisitId = Guid.NewGuid(), IssuedAtUtc = start, Total = 100m };
        var nextDayBill = new GroomingBill { VisitId = Guid.NewGuid(), IssuedAtUtc = end, Total = 70m };

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        db.AddRange(
            new RetailSale { Id = Guid.NewGuid(), RecordedAtUtc = start.AddSeconds(-1), VoidedAtUtc = start, Total = 20m,
                Tendered = 20m, PaymentMethod = RetailPaymentMethod.Online, OnlinePaymentReference = "REPORT-ONLINE-1",
                VatRate = 0.12m, VatAmount = 2.14m },
            new RetailSale { Id = Guid.NewGuid(), RecordedAtUtc = start, VoidedAtUtc = end, Total = 100m,
                Tendered = 100m, VatRate = 0.12m, VatAmount = 10.71m },
            new RetailSale { Id = Guid.NewGuid(), RecordedAtUtc = end, Total = 180m, Tendered = 180m,
                PaymentMethod = RetailPaymentMethod.Online, OnlinePaymentReference = "REPORT-ONLINE-2" },
            oldBill, newBill, nextDayBill,
            new GroomingCashPayment { Id = Guid.NewGuid(), VisitId = oldBill.VisitId, RecordedAtUtc = start.AddSeconds(-1), Amount = 40m },
            new GroomingCashPayment { Id = Guid.NewGuid(), VisitId = oldBill.VisitId, RecordedAtUtc = start, Amount = 60m, Tendered = 100m },
            new GroomingCashPayment { Id = Guid.NewGuid(), VisitId = oldBill.VisitId, RecordedAtUtc = end, Amount = 150m },
            new OffsiteBooking { ConfirmedAtUtc = start, VerifiedDeposit = 50m },
            new WalkInEntry { ArrivedAtUtc = start.AddMinutes(-20), CalledAtUtc = start },
            new WalkInEntry { ArrivedAtUtc = start.AddHours(1), CalledAtUtc = start.AddHours(1).AddMinutes(10) },
            new CashDrawerShift { ClosedAtUtc = start, ExpectedAtClose = 100m, CountedCash = 90m },
            new CashDrawerShift { ClosedAtUtc = start.AddHours(2), ExpectedAtClose = 100m, CountedCash = 105m });
        await db.SaveChangesAsync(token);

        using var managerClient = app.CreateBrowser();
        using var managerSignIn = await LocalAppFactory.SignInAsync(managerClient, manager);
        using var adminClient = app.CreateBrowser();
        using var adminSignIn = await LocalAppFactory.SignInAsync(adminClient, admin);
        using var cashierClient = app.CreateBrowser();
        using var cashierSignIn = await LocalAppFactory.SignInAsync(cashierClient, cashier);

        const string report = "/Reports/Operations";
        const string day = "?date=2026-11-01&monthly=false";
        const string month = "?date=2026-11-15&monthly=true";
        using var page = await managerClient.GetAsync(report + day, token);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.True(page.Headers.CacheControl?.NoStore);
        var html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync(token))!;
        Assert.Contains("Download PDF", html);
        Assert.Contains("id=\"report-filters\"", html);
        Assert.DoesNotContain("Download CSV", html);
        Assert.Contains("Philippine time", html);
        Assert.Contains(">₱250.00</td>", html);
        Assert.Contains(">15 min</td>", html);
        AssertMetric(html, "Retail sales before refunds", "₱100.00");
        AssertMetric(html, "Retail refunds recorded", "₱20.00");
        AssertMetric(html, "Retail sales less refunds recorded", "₱80.00");
        AssertMetric(html, "Retail VAT recorded on sales", "₱10.71");
        AssertMetric(html, "Retail VAT recorded on refunds", "₱2.14");
        AssertMetric(html, "Retail VAT less refunds recorded", "₱8.57");
        AssertMetric(html, "Cash sales", "₱100.00");
        AssertMetric(html, "Cash refunds", "₱0.00");
        AssertMetric(html, "Net cash retail", "₱100.00");
        AssertMetric(html, "Online sales", "₱0.00");
        AssertMetric(html, "Online refunds", "₱20.00");
        AssertMetric(html, "Net online retail", "-₱20.00");
        AssertMetric(html, "Grooming billed", "₱100.00");
        AssertMetric(html, "Grooming cash received", "₱60.00");
        AssertMetric(html, "Verified home-service deposits", "₱50.00");
        Assert.Contains("operations-bar-track", html);
        Assert.Contains("width: 50%", html);
        Assert.Contains("Grooming bills and payments", html);
        Assert.Contains("Appointments and walk-ins", html);
        Assert.Contains("Negative values extend left of zero.", html);
        Assert.Contains("width: 10%; margin-left: 40%", html);

        const string payments = "?reportType=RetailPayments&from=2026-11-01&to=2026-11-01&includeCharts=true";
        using var chartExport = await adminClient.GetAsync(report + "/Export" + payments, token);
        chartExport.EnsureSuccessStatusCode();
        var chartBytes = await chartExport.Content.ReadAsByteArrayAsync(token);
        using var chartPdf = PdfReader.Open(new MemoryStream(chartBytes), PdfDocumentOpenMode.Import);
        var chartPage = Encoding.Latin1.GetString(chartPdf.Pages[1].Contents.CreateSingleContent().Stream.UnfilteredValue);
        Assert.Contains("Negative values extend left of zero.", chartPage);
        Assert.Contains("PHP -20.00", chartPage);
        Assert.Matches(@"\bre\b", chartPage);
        AssertMetric(html, "Cash drawer shortages", "₱10.00");
        AssertMetric(html, "Cash drawer overages", "₱5.00");
        AssertMetric(html, "Walk-ins added", "1");
        AssertMetric(html, "Walk-ins called", "2");

        using var export = await adminClient.GetAsync(report + "/Export" + day, token);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.True(export.Headers.CacheControl?.NoStore);
        await AssertRestrictedPdfAsync(export, "operations-2026-11-01.pdf", "2026-11-01", "PHP -20.00", token);

        var monthly = WebUtility.HtmlDecode(await managerClient.GetStringAsync(report + month, token))!;
        AssertMetric(monthly, "Retail sales before refunds", "₱280.00");
        AssertMetric(monthly, "Retail refunds recorded", "₱120.00");
        AssertMetric(monthly, "Cash sales", "₱100.00");
        AssertMetric(monthly, "Cash refunds", "₱100.00");
        AssertMetric(monthly, "Net cash retail", "₱0.00");
        AssertMetric(monthly, "Online sales", "₱180.00");
        AssertMetric(monthly, "Online refunds", "₱20.00");
        AssertMetric(monthly, "Net online retail", "₱160.00");
        AssertMetric(monthly, "Grooming cash received", "₱210.00");
        AssertMetric(monthly, "Outstanding grooming balance at period end", "₱170.00");
        AssertMetric(monthly, "Retail sales without saved VAT details", "1");
        using var monthlyExport = await managerClient.GetAsync(report + "/Export" + month, token);
        await AssertRestrictedPdfAsync(monthlyExport, "operations-2026-11.pdf", "2026-11-01 to 2026-11-30", "PHP 160.00", token);

        using var invalid = await managerClient.GetAsync(report + "?date=bad-date", token);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var denied = await cashierClient.GetAsync(report + day, token);
        Assert.Contains("/Account/AccessDenied", denied.Headers.Location?.OriginalString);
        using var deniedExport = await cashierClient.GetAsync(report + "/Export" + day, token);
        Assert.Contains("/Account/AccessDenied", deniedExport.Headers.Location?.OriginalString);
        using var removedSmsQueue = await managerClient.GetAsync(report + "/Sms", token);
        Assert.Equal(HttpStatusCode.NotFound, removedSmsQueue.StatusCode);
    }

    private static void AssertMetric(string html, string label, string value) =>
        Assert.Matches($""">{System.Text.RegularExpressions.Regex.Escape(label)}</th>\s*<td class="text-end">{System.Text.RegularExpressions.Regex.Escape(value)}</td>""", html);

    private static async Task AssertRestrictedPdfAsync(HttpResponseMessage response, string fileName,
        string date, string metric, CancellationToken token)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(fileName, response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        var bytes = await response.Content.ReadAsByteArrayAsync(token);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
        using var pdf = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);
        Assert.False(pdf.SecuritySettings.PermitModifyDocument);
        Assert.False(pdf.SecuritySettings.PermitAnnotations);
        Assert.False(pdf.SecuritySettings.PermitFormsFill);
        Assert.False(pdf.SecuritySettings.PermitAssembleDocument);
        Assert.True(pdf.SecuritySettings.PermitPrint);
        Assert.Throws<PdfReaderException>(() => PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Modify));
        Assert.Equal(1, pdf.PageCount);
        var page = pdf.Pages[0];
        var content = Encoding.Latin1.GetString(page.Contents.CreateSingleContent().Stream.UnfilteredValue);
        Assert.Contains(date, content);
        Assert.Contains("Retail VAT less refunds recorded", content);
        Assert.Contains("Retail sales and refunds by payment method", content);
        Assert.Contains("Net cash retail", content);
        Assert.Contains("Net online retail", content);
        Assert.Contains("Inventory movements", content);
        Assert.Contains(metric, content);
    }
}
