using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PawsNClaws.Application.Features.Payroll;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.Local.Models;

namespace PawsNClaws.IntegrationTests;

public sealed class AttendancePayrollTests
{
    [Fact]
    public async Task Payroll_uses_recorded_attendance_and_the_effective_pay_rate()
    {
        var token = TestContext.Current.CancellationToken;
        await using var app = new LocalAppFactory();
        var manager = await app.CreateEmployeeAsync(LocalRoles.Manager);
        var admin = await app.CreateEmployeeAsync(LocalRoles.Admin);
        var cashier = await app.CreateEmployeeAsync(LocalRoles.Cashier);
        using var managerBrowser = app.CreateBrowser();
        using var adminBrowser = app.CreateBrowser();
        using var cashierBrowser = app.CreateBrowser();
        using var managerLogin = await LocalAppFactory.SignInAsync(managerBrowser, manager);
        using var adminLogin = await LocalAppFactory.SignInAsync(adminBrowser, admin);
        using var cashierLogin = await LocalAppFactory.SignInAsync(cashierBrowser, cashier);
        Assert.Equal(HttpStatusCode.Redirect, managerLogin.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, adminLogin.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, cashierLogin.StatusCode);

        using var deniedAttendance = await cashierBrowser.GetAsync("/Attendance", token);
        AssertDenied(deniedAttendance);
        var managerCsrf = await LocalAppFactory.GetAntiforgeryTokenAsync(managerBrowser, "/Attendance?date=2025-02-01");
        var adminCsrf = await LocalAppFactory.GetAntiforgeryTokenAsync(adminBrowser, "/Attendance?date=2025-02-01");
        using var self = await RecordAsync(managerBrowser, manager.Id, "2025-02-01", "Worked", managerCsrf);
        AssertDenied(self);
        using var managerAttendance = await RecordAsync(adminBrowser, manager.Id, "2025-02-01", "Worked", adminCsrf);
        Assert.Equal(HttpStatusCode.Redirect, managerAttendance.StatusCode);
        Assert.Equal("/Attendance", managerAttendance.Headers.Location?.OriginalString.Split('?')[0]);

        var rateFields = new Dictionary<string, string>
        {
            ["employeeId"] = cashier.Id.ToString(), ["salary"] = "20000", ["date"] = "2025-01-01",
            ["__RequestVerificationToken"] = managerCsrf
        };
        using var deniedRate = await PostAsync(managerBrowser, "/Attendance/rate", rateFields);
        AssertDenied(deniedRate);
        rateFields["__RequestVerificationToken"] = adminCsrf;
        using var savedRate = await PostAsync(adminBrowser, "/Attendance/rate", rateFields);
        Assert.Equal(HttpStatusCode.Redirect, savedRate.StatusCode);
        Assert.Equal("/Attendance", savedRate.Headers.Location?.OriginalString.Split('?')[0]);

        var employeeInputs = $"/Payroll/employee-inputs?employeeId={cashier.Id}&month=2025-02&cutoff=1";
        using var incomplete = JsonDocument.Parse(await managerBrowser.GetStringAsync(employeeInputs, token));
        Assert.Contains("15", incomplete.RootElement.GetProperty("error").GetString());

        for (var day = 1; day <= 15; day++)
        {
            var status = day switch { 13 => "Absent", 14 or 15 => "DayOff", _ => "Worked" };
            using var recorded = await RecordAsync(managerBrowser, cashier.Id, $"2025-02-{day:00}", status, managerCsrf);
            Assert.Equal(HttpStatusCode.Redirect, recorded.StatusCode);
            Assert.Equal("/Attendance", recorded.Headers.Location?.OriginalString.Split('?')[0]);
        }

        using var inputs = JsonDocument.Parse(await managerBrowser.GetStringAsync(employeeInputs, token));
        Assert.Equal(12, inputs.RootElement.GetProperty("daysWorked").GetInt32());
        Assert.Equal(1, inputs.RootElement.GetProperty("daysAbsent").GetInt32());
        Assert.Equal(20000m, inputs.RootElement.GetProperty("monthlyBasicSalary").GetDecimal());
        Assert.Equal(JsonValueKind.Null, inputs.RootElement.GetProperty("error").ValueKind);

        using var payroll = await PostAsync(managerBrowser, "/Payroll/new", new()
        {
            ["Input.EmployeeId"] = cashier.Id.ToString(),
            ["Input.Month"] = "2025-02", ["Input.Cutoff"] = "1", ["Input.UseEmployeeRecords"] = "true",
            ["Input.DaysWorked"] = "3", ["Input.DaysAbsent"] = "0", ["Input.MonthlyBasicSalary"] = "50000",
            ["Input.OvertimeHours"] = "0", ["intent"] = "save",
            ["__RequestVerificationToken"] = await LocalAppFactory.GetAntiforgeryTokenAsync(managerBrowser, "/Payroll/new")
        });
        Assert.Equal(HttpStatusCode.Redirect, payroll.StatusCode);

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var entry = await db.Set<PayrollEntry>().SingleAsync(token);
        Assert.Equal(PayrollStatus.Pending, entry.Status);
        var snapshot = JsonSerializer.Deserialize<PayrollSnapshot>(entry.Snapshot);
        Assert.NotNull(snapshot);
        Assert.Equal(12, snapshot.Input.DaysWorked);
        Assert.Equal(1, snapshot.Input.DaysAbsent);
        Assert.Equal(20000m, snapshot.Input.MonthlyBasicSalary);

        Task<HttpResponseMessage> PostAsync(HttpClient browser, string path, Dictionary<string, string> fields) =>
            browser.PostAsync(path, new FormUrlEncodedContent(fields), token);

        Task<HttpResponseMessage> RecordAsync(HttpClient browser, Guid employeeId, string date, string status, string csrf) =>
            PostAsync(browser, "/Attendance/record", new()
            {
                ["employeeId"] = employeeId.ToString(), ["date"] = date, ["status"] = status,
                ["__RequestVerificationToken"] = csrf
            });
    }

    [Fact]
    public async Task Compensation_settings_are_admin_only_and_control_both_cutoff_estimates_and_manual_payroll()
    {
        var token = TestContext.Current.CancellationToken;
        await using var app = new LocalAppFactory();
        var manager = await app.CreateEmployeeAsync(LocalRoles.Manager);
        var admin = await app.CreateEmployeeAsync(LocalRoles.Admin);
        var cashier = await app.CreateEmployeeAsync(LocalRoles.Cashier);
        using var managerBrowser = app.CreateBrowser();
        using var adminBrowser = app.CreateBrowser();
        using var managerLogin = await LocalAppFactory.SignInAsync(managerBrowser, manager);
        using var adminLogin = await LocalAppFactory.SignInAsync(adminBrowser, admin);

        const string profile = "/Employees/Compensation";
        const string payroll = "/Payroll/new";
        using var deniedPage = await managerBrowser.GetAsync(profile, token);
        AssertDenied(deniedPage);
        Assert.Contains("Employee compensation and benefits", await adminBrowser.GetStringAsync(profile, token));
        var payrollPage = await managerBrowser.GetStringAsync(payroll, token);
        Assert.Contains("data-payroll-manual-figures", payrollPage);
        Assert.Contains("hidden=\"hidden\" disabled=\"disabled\" data-payroll-manual-figures", payrollPage);
        Assert.DoesNotContain("name=\"Input.MonthlyBasicSalary\"", payrollPage);

        var managerCsrf = await LocalAppFactory.GetAntiforgeryTokenAsync(managerBrowser, payroll);
        var settings = new Dictionary<string, string>
        {
            ["EmployeeId"] = cashier.Id.ToString(), ["Month"] = "2025-01", ["MonthlySalary"] = "20000",
            ["PayGrade"] = "Retail 1", ["PhilHealthApplies"] = "true",
            ["__RequestVerificationToken"] = managerCsrf
        };
        using var deniedSave = await PostAsync(managerBrowser, profile, settings);
        AssertDenied(deniedSave);
        settings["__RequestVerificationToken"] = await LocalAppFactory.GetAntiforgeryTokenAsync(adminBrowser, profile);
        using var saved = await PostAsync(adminBrowser, profile, settings);
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);

        var figures = new Dictionary<string, string>
        {
            ["Input.EmployeeId"] = cashier.Id.ToString(), ["Input.Month"] = "2025-02", ["Input.Cutoff"] = "1",
            ["Input.UseEmployeeRecords"] = "false", ["Input.DaysWorked"] = "10", ["Input.DaysAbsent"] = "0",
            ["Input.MonthlyBasicSalary"] = "90000", ["Input.SssApplies"] = "true", ["Input.PhilHealthApplies"] = "false",
            ["Input.PagIbigApplies"] = "true", ["__RequestVerificationToken"] = managerCsrf
        };
        using var firstResponse = await PostAsync(managerBrowser, "/Payroll/calculate", figures);
        firstResponse.EnsureSuccessStatusCode();
        using var first = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync(token));
        Assert.Equal(PhilippineMoney.Format(0m), first.RootElement.GetProperty("employeeContributions").GetString());

        figures["Input.Cutoff"] = "2";
        using var secondResponse = await PostAsync(managerBrowser, "/Payroll/calculate", figures);
        secondResponse.EnsureSuccessStatusCode();
        using var second = JsonDocument.Parse(await secondResponse.Content.ReadAsStringAsync(token));
        Assert.Equal(PhilippineMoney.Format(0m), second.RootElement.GetProperty("employeeSss").GetString());
        Assert.Equal(PhilippineMoney.Format(500m), second.RootElement.GetProperty("employeePhilHealth").GetString());
        Assert.Equal(PhilippineMoney.Format(0m), second.RootElement.GetProperty("employeePagIbig").GetString());

        using var posted = await PostAsync(managerBrowser, payroll, figures);
        Assert.Equal(HttpStatusCode.Redirect, posted.StatusCode);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var entry = await db.Set<PayrollEntry>().SingleAsync(token);
        var snapshot = JsonSerializer.Deserialize<PayrollSnapshot>(entry.Snapshot);
        Assert.NotNull(snapshot);
        Assert.Equal(20_000m, snapshot.Input.MonthlyBasicSalary);
        Assert.Equal(500m, snapshot.Calculation.EmployeeContributions);
        Assert.Equal(500m, snapshot.Calculation.EmployerContributions);
        Assert.True(await db.EmployeeAuditLogs.AnyAsync(log => log.Action == "Employee.CompensationSaved", token));

        Task<HttpResponseMessage> PostAsync(HttpClient browser, string path, Dictionary<string, string> fields) =>
            browser.PostAsync(path, new FormUrlEncodedContent(fields), token);
    }

    private static void AssertDenied(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.Forbidden) return;
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/AccessDenied", response.Headers.Location?.OriginalString);
    }
}
