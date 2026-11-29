using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Application;
using PawsNClaws.Application.Features.Employees.Interfaces;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Local.Models;

namespace PawsNClaws.Local.Controllers;

[Authorize(Roles = LocalRoles.Admin)]
[Authorize(Policy = Permissions.UsersView)]
public sealed class EmployeeAuditLogsController : Controller
{
    private readonly IEmployeeAuditLogService _auditLogs;

    public EmployeeAuditLogsController(
        IEmployeeAuditLogService auditLogs)
    {
        _auditLogs = auditLogs;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        int page = 1,
        string? name = null,
        [FromQuery(Name = "event")] string? action = null,
        DateOnly? from = null,
        DateOnly? through = null,
        CancellationToken cancellationToken = default)
    {
        name = name?.Trim();
        if (!ModelState.IsValid || page < 1 || name?.Length > 100 || action?.Length > 64 ||
            !PhilippineDateTime.ValidFilterRange(from, through))
            return BadRequest();

        ViewData["Filters"] = new Dictionary<string, string?>
        {
            ["name"] = name,
            ["event"] = action,
            ["from"] = from?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ["through"] = through?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
        };
        var result = await _auditLogs.GetPageAsync(
            page,
            TablePagination.PageSize,
            name,
            action,
            PhilippineDateTime.StartUtc(from),
            PhilippineDateTime.StartUtc(through?.AddDays(1)),
            cancellationToken);

        return View(result);
    }
}
