using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Application.Features.Notifications;
using PawsNClaws.Application.Features.Reports;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Local.Models;
using PawsNClaws.Local.Reports;

namespace PawsNClaws.Local.Controllers;

[Authorize(Policy = Permissions.ReportsView, Roles = LocalRoles.Admin + "," + LocalRoles.Manager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("Reports/Operations")]
public sealed class OperationsReportsController(IOperationsReports reports, ISmsQueueStatus smsQueue) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(DateOnly? date, bool monthly, DateOnly? from, DateOnly? to,
        OperationsReportType? reportType, CancellationToken token)
    {
        if (ModelState.IsValid && !date.HasValue && !monthly && !from.HasValue && !to.HasValue && !reportType.HasValue)
        {
            var today = PhilippineDateTime.Today;
            return View(new OperationsReportForm(today, today, null, null));
        }

        var page = await ReadAsync(date, monthly, from, to, reportType, token);
        return page is null ? BadRequest("Choose a report type and a valid date range.")
            : View(new OperationsReportForm(page.FirstDay, page.LastDay, page.ReportType, page));
    }

    [HttpGet("Sms")]
    public async Task<IActionResult> Sms(bool needsReview, CancellationToken token)
    {
        if (!ModelState.IsValid) return BadRequest();
        ViewData["NeedsReview"] = needsReview;
        return View(await smsQueue.ListAsync(token, needsReview));
    }

    [HttpGet("Export")]
    public async Task<IActionResult> Export(DateOnly? date, bool monthly, DateOnly? from, DateOnly? to,
        OperationsReportType? reportType, CancellationToken token)
    {
        var page = await ReadAsync(date, monthly, from, to, reportType, token);
        if (page is null) return BadRequest("Choose a report type and a valid date range.");
        var period = page.ReportType.HasValue && page.FirstDay != page.LastDay
            ? $"{page.FirstDay:yyyy-MM-dd}-to-{page.LastDay:yyyy-MM-dd}"
            : page.Monthly ? $"{page.FirstDay:yyyy-MM}" : $"{page.FirstDay:yyyy-MM-dd}";
        return File(OperationsReportPdf.Render(page), "application/pdf", $"operations-{period}.pdf");
    }

    private async Task<OperationsReportPage?> ReadAsync(DateOnly? date, bool monthly, DateOnly? from, DateOnly? to,
        OperationsReportType? reportType, CancellationToken token)
    {
        if (!ModelState.IsValid) return null;

        if (from.HasValue || to.HasValue || reportType.HasValue)
        {
            if (date.HasValue || monthly || from is not { } firstDay || to is not { } lastDay ||
                reportType is not { } type || !Enum.IsDefined(type) || !PhilippineDateTime.ValidFilterRange(firstDay, lastDay))
                return null;

            return new(firstDay, false, firstDay, lastDay, await ReadRangeAsync(firstDay, lastDay, token), type);
        }

        var selected = date ?? PhilippineDateTime.Today;
        if (selected == DateOnly.MinValue || selected.Year == 9999) return null;
        var first = monthly ? new DateOnly(selected.Year, selected.Month, 1) : selected;
        if (first == DateOnly.MinValue) return null;
        var last = monthly ? first.AddMonths(1).AddDays(-1) : first;
        return new(selected, monthly, first, last, await ReadRangeAsync(first, last, token));
    }

    private Task<OperationsReport> ReadRangeAsync(DateOnly first, DateOnly last, CancellationToken token) =>
        reports.ReadAsync(PhilippineDateTime.ToUtc(first.ToDateTime(TimeOnly.MinValue)),
            PhilippineDateTime.ToUtc(last.AddDays(1).ToDateTime(TimeOnly.MinValue)), token);
}
