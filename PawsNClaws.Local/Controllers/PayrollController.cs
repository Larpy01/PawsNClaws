using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Application.Features.Payroll;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Local.Models;
using PawsNClaws.Local.Reports;

namespace PawsNClaws.Local.Controllers;

[Route("Payroll")]
[Authorize(Roles = LocalRoles.Admin + "," + LocalRoles.Manager)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PayrollController(IPayrollService payroll) : Controller
{
    private bool IsAdmin => User.IsInRole(LocalRoles.Admin);

    [HttpGet("employee-inputs")]
    public async Task<IActionResult> EmployeeInputs(Guid employeeId, string? month, int cutoff, CancellationToken token) =>
        Json(await payroll.EmployeeInputsAsync(User, employeeId, month, cutoff, token));

    [HttpPost("calculate")]
    public async Task<IActionResult> Calculate([Bind(Prefix = "Input")] PayrollInput input, CancellationToken token)
    {
        if (!await ApplyEmployeeRecordsAsync(input, token)) return BadRequest();

        var amounts = PayrollCalculation.Calculate(input);
        return Json(new
        {
            grossPay = PhilippineMoney.Format(amounts.Gross),
            absenceDeduction = PhilippineMoney.Format(amounts.AbsenceDeduction),
            overtimePay = PhilippineMoney.Format(amounts.OvertimePay),
            premiumWorkPay = PhilippineMoney.Format(amounts.PremiumWorkPay),
            taxablePay = PhilippineMoney.Format(amounts.TaxablePay),
            withholding = PhilippineMoney.Format(amounts.Withholding),
            employeeSss = PhilippineMoney.Format(amounts.EmployeeSss),
            employeePhilHealth = PhilippineMoney.Format(amounts.EmployeePhilHealth),
            employeePagIbig = PhilippineMoney.Format(amounts.EmployeePagIbig),
            employeeContributions = PhilippineMoney.Format(amounts.EmployeeContributions),
            netPay = PhilippineMoney.Format(amounts.NetPay)
        });
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(int page = 1, CancellationToken token = default)
    {
        if (!ModelState.IsValid || page is < 1 or > 10_000) return BadRequest();
        ViewData["Page"] = page;
        return View(await payroll.ListAsync(User, page, token));
    }

    [HttpGet("new")]
    [HttpGet("{id:guid}/edit")]
    public async Task<IActionResult> Form([FromRoute] Guid? id, CancellationToken token)
    {
        if (!id.HasValue)
            return await EditorAsync(new PayrollInput { Month = PhilippineDateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                Cutoff = PhilippineDateTime.Today.Day <= 15 ? 1 : 2, UseEmployeeRecords = true, DaysAbsent = 0 },
                null, null, null, token);
        var payrollDetails = await payroll.FindAsync(User, id.Value, token);
        if (payrollDetails is null) return NotFound();
        if (IsAdmin || payrollDetails.Entry.Status is not (PayrollStatus.Pending or PayrollStatus.Returned))
            return RedirectToAction(nameof(Details), new { id });
        var existing = payrollDetails.Snapshot.Input;
        if (existing.OvertimeHours.GetValueOrDefault() != 0 || existing.PremiumWork.Count > 0 ||
            existing.CashAdvance != 0 || existing.Shortage != 0)
            existing.UseEmployeeRecords = false;
        return await EditorAsync(existing, id, payrollDetails.Entry.Revision, null, token);
    }

    [HttpPost("new")]
    [HttpPost("{id:guid}/edit")]
    public async Task<IActionResult> Form([FromRoute] Guid? id, [Bind(Prefix = "Input")] PayrollInput input,
        Guid? revision, string? intent, CancellationToken token)
    {
        if (id.HasValue)
        {
            var details = await payroll.FindAsync(User, id.Value, token);
            if (details is null) return NotFound();
            input.EmployeeId = details.Entry.EmployeeId;
            input.Month = details.Entry.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            input.Cutoff = details.Entry.Cutoff;
        }
        if (!await ApplyEmployeeRecordsAsync(input, token)) return await EditorAsync(input, id, revision, null, token);
        if (intent == "preview")
        {
            var preview = PayrollCalculation.Calculate(input);
            if (preview.NetPay < 0) ModelState.AddModelError(string.Empty, "Deductions exceed gross pay. Review the amounts before continuing.");
            return await EditorAsync(input, id, revision, preview, token);
        }
        var result = await payroll.SubmitAsync(User, id, revision, input, token);
        if (result.Error is null)
            return Finish(result, IsAdmin ? "Payroll calculated and approved." : "Payroll request sent to Admin for approval.", result.Id!.Value);
        ModelState.AddModelError(string.Empty, result.Error);
        return await EditorAsync(input, id, revision, null, token);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken token) =>
        await payroll.FindAsync(User, id, token) is { } details ? View(details) : NotFound();

    [HttpPost("{id:guid}/review")]
    [Authorize(Roles = LocalRoles.Admin)]
    public async Task<IActionResult> Review(Guid id, Guid revision, bool? approve, string? note, CancellationToken token) =>
        !ModelState.IsValid || !approve.HasValue ? BadRequest() : Finish(
            await payroll.ReviewAsync(User, id, revision, approve.Value, note, token),
            approve.Value ? "Payroll approved." : "Payroll request returned to the Manager.", id);

    [HttpPost("{id:guid}/paid")]
    [Authorize(Roles = LocalRoles.Admin)]
    public async Task<IActionResult> Paid(Guid id, Guid revision, CancellationToken token) =>
        !ModelState.IsValid ? BadRequest() : Finish(await payroll.RecordPaidAsync(User, id, revision, token),
            "Payroll marked paid.", id);

    [HttpGet("{id:guid}/payslip")]
    public async Task<IActionResult> Payslip(Guid id, CancellationToken token)
    {
        var details = await payroll.FindAsync(User, id, token);
        if (details is null || details.Entry.Status is not (PayrollStatus.Approved or PayrollStatus.Paid)) return NotFound();
        return File(PayrollPayslipPdf.Render(details), "application/pdf", $"payslip-{details.Entry.Month:yyyy-MM}-{details.Entry.Cutoff}-{id:N}.pdf");
    }

    private async Task<bool> ApplyEmployeeRecordsAsync(PayrollInput input, CancellationToken token)
    {
        var recorded = await payroll.EmployeeInputsAsync(User, input.EmployeeId.GetValueOrDefault(), input.Month, input.Cutoff, token);
        var error = input.UseEmployeeRecords ? recorded.Error : recorded.CompensationError;
        if (error is not null)
        {
            ModelState.AddModelError(string.Empty, error);
            return false;
        }
        recorded.ApplyTo(input);
        ModelState.Remove("Input.MonthlyBasicSalary");
        ModelState.Remove("Input.SssApplies");
        ModelState.Remove("Input.PhilHealthApplies");
        ModelState.Remove("Input.PagIbigApplies");
        if (input.UseEmployeeRecords)
        {
            ModelState.Remove("Input.DaysWorked");
            ModelState.Remove("Input.DaysAbsent");
        }
        return ModelState.IsValid && TryValidateModel(input, "Input");
    }

    private async Task<IActionResult> EditorAsync(PayrollInput input, Guid? id, Guid? revision, PayrollCalculation? preview, CancellationToken token) =>
        View("Form", new PayrollPage(input, await payroll.EmployeesAsync(User, token), IsAdmin, id, revision, preview));

    private IActionResult Finish(PayrollResult result, string message, Guid id)
    {
        TempData[result.Error is null ? "PayrollSuccess" : "PayrollError"] = result.Error ?? message;
        return RedirectToAction(nameof(Details), new { id });
    }
}
