using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json.Serialization;

namespace PawsNClaws.Application.Features.Payroll;

public class PayrollAmountsInput : IValidatableObject
{
    protected const string Maximum = "999999999";

    [Range(1, 2), Display(Name = "Payroll cutoff")]
    public int Cutoff { get; set; } = 1;
    [Required, Display(Name = "Payroll month")]
    public string? Month { get; set; }
    [Required, Range(0, 16), Display(Name = "Days worked")]
    public int? DaysWorked { get; set; }
    [Required, Range(0, 16), Display(Name = "Days absent without pay")]
    public int? DaysAbsent { get; set; }
    [Required, Range(typeof(decimal), "0", "256"), Display(Name = "Ordinary workday overtime hours")]
    public decimal? OvertimeHours { get; set; } = 0;
    [Range(typeof(decimal), "0.01", Maximum), Display(Name = "Monthly basic salary (pay grade)")]
    public decimal MonthlyBasicSalary { get; set; }
    public bool SssApplies { get; set; } = true;
    public bool PhilHealthApplies { get; set; } = true;
    public bool PagIbigApplies { get; set; } = true;
    [Range(typeof(decimal), "0", Maximum), Display(Name = "Cash advance installment")]
    public decimal CashAdvance { get; set; }
    [Range(typeof(decimal), "0", Maximum), Display(Name = "Cash shortage deduction")]
    public decimal Shortage { get; set; }
    public List<PayrollPremiumWork> PremiumWork { get; set; } = [];

    public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MonthlyBasicSalary != decimal.Round(MonthlyBasicSalary, 2))
            yield return new("Enter monthly basic salary with no more than two decimal places.", [nameof(MonthlyBasicSalary)]);
        if (!DateOnly.TryParseExact(Month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month))
        {
            yield return new("Choose a valid payroll month.", [nameof(Month)]);
        }
        else if (DaysWorked + DaysAbsent > (Cutoff == 1 ? 15 : DateTime.DaysInMonth(month.Year, month.Month) - 15))
        {
            yield return new("Days worked and days absent must fit within the selected cutoff.", [nameof(DaysWorked), nameof(DaysAbsent)]);
        }
        if (OvertimeHours is decimal hours && hours != decimal.Round(hours, 2))
            yield return new("Enter overtime hours with no more than two decimal places.", [nameof(OvertimeHours)]);
        var premiumDates = new HashSet<DateOnly>();
        for (var index = 0; index < PremiumWork.Count; index++)
        {
            var work = PremiumWork[index];
            var field = $"${nameof(PremiumWork)}[{index}]";
            var errors = new List<ValidationResult>();
            Validator.TryValidateObject(work, new ValidationContext(work), errors, validateAllProperties: true);
            foreach (var error in errors)
                yield return new(error.ErrorMessage, error.MemberNames.Select(member => $"{field}.{member}"));
            if (work.Date is DateOnly date &&
                (date.Year != month.Year || date.Month != month.Month || (date.Day <= 15 ? 1 : 2) != Cutoff || !premiumDates.Add(date)))
                yield return new("Enter a unique work date within this cutoff.", [$"{field}.{nameof(work.Date)}"]);
            if (work.Hours is decimal premiumHours && premiumHours != decimal.Round(premiumHours, 2))
                yield return new("Enter hours with no more than two decimal places.", [$"{field}.{nameof(work.Hours)}"]);
        }
        if (PremiumWork.Count > DaysWorked)
            yield return new("Include each holiday or rest day worked in the Days worked total.", [nameof(DaysWorked)]);
        if (OvertimeHours > (DaysWorked - PremiumWork.Count) * 16)
            yield return new("Ordinary overtime hours must fit within the ordinary days worked.", [nameof(OvertimeHours)]);
    }

    internal decimal DailyRate => MonthlyBasicSalary * 12m / 365m;
    internal decimal AbsenceDeduction => decimal.Min(CutoffBasicPay,
        decimal.Round(DaysAbsent.GetValueOrDefault() * DailyRate, 2, MidpointRounding.AwayFromZero));
    internal decimal EarnedBasicPay => CutoffBasicPay - AbsenceDeduction;

    internal decimal CutoffBasicPay
    {
        get
        {
            var firstCutoffPay = decimal.Round(MonthlyBasicSalary / 2m, 2, MidpointRounding.AwayFromZero);
            return Cutoff == 1 ? firstCutoffPay : MonthlyBasicSalary - firstCutoffPay;
        }
    }
}

public sealed class PayrollInput : PayrollAmountsInput
{
    public bool UseEmployeeRecords { get; set; }

    public const string RulesVersion = "PH-SEMI-MONTHLY-COMPENSATION-2026-12";

    // Older snapshots retain the pay amounts and tax treatment used when they were created.
    private decimal? recordedBasicPay;
    [JsonInclude]
    public decimal BasicPay { get => recordedBasicPay ?? EarnedBasicPay; private set => recordedBasicPay = value; }
    [JsonInclude]
    public decimal TaxableEarnings { get; private set; }
    [JsonInclude]
    public decimal ExemptEarnings { get; private set; }
    [JsonInclude]
    public decimal ExemptBasicPay { get; private set; }
    [JsonInclude]
    public decimal MonthlySssAdditionalPay { get; private set; }
    [JsonInclude]
    public decimal MonthlyPagIbigAdditionalPay { get; private set; }
    [JsonInclude]
    public string? TaxNote { get; private set; }

    public bool HasLegacyPayAdjustments() =>
        BasicPay != EarnedBasicPay || TaxableEarnings != 0 || ExemptEarnings != 0 || ExemptBasicPay != 0
        || MonthlySssAdditionalPay != 0 || MonthlyPagIbigAdditionalPay != 0 || !string.IsNullOrWhiteSpace(TaxNote);

    [Required, Display(Name = "Employee")]
    public Guid? EmployeeId { get; set; }
    [StringLength(150), Display(Name = "Cash advance authorization reference")]
    public string? AdvanceAuthorization { get; set; }
    [Range(typeof(decimal), "0", Maximum), Display(Name = "Documented actual shortage")]
    public decimal ActualShortage { get; set; }
    [Range(typeof(decimal), "0", Maximum), Display(Name = "Employee wages for the affected week")]
    public decimal WeeklyWage { get; set; }
    [Range(typeof(decimal), "0", Maximum), Display(Name = "Other loss deductions in that week")]
    public decimal OtherWeeklyLossDeductions { get; set; }
    [StringLength(150), Display(Name = "Shortage investigation or authorization reference")]
    public string? ShortageReference { get; set; }
    [Display(Name = "Responsibility was established, the employee had a chance to respond, and the deduction is lawful")]
    public bool ShortageReviewed { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;
        if (CashAdvance > 0 && string.IsNullOrWhiteSpace(AdvanceAuthorization))
            yield return new("Enter the reference for the authorized cash advance repayment.", [nameof(AdvanceAuthorization)]);
        if (Shortage > 0)
        {
            if (!ShortageReviewed || string.IsNullOrWhiteSpace(ShortageReference))
                yield return new("Record the shortage review and its supporting reference.", [nameof(ShortageReference)]);
            if (Shortage > ActualShortage || Shortage + OtherWeeklyLossDeductions > WeeklyWage * .20m)
                yield return new("A shortage deduction cannot exceed the documented loss or the available 20% weekly wage limit.", [nameof(Shortage)]);
        }
    }
}

public sealed record PayrollCalculation(decimal Gross, decimal SalaryCredit, decimal EmployeeSss, decimal EmployerSss,
    decimal EmployerEc, decimal EmployeePhilHealth, decimal EmployerPhilHealth, decimal EmployeePagIbig,
    decimal EmployerPagIbig, decimal TaxablePay, decimal Withholding, decimal NetPay, decimal ThirteenthMonthAccrual)
{
    public decimal EmployeeContributions => EmployeeSss + EmployeePhilHealth + EmployeePagIbig;
    public decimal EmployerContributions => EmployerSss + EmployerEc + EmployerPhilHealth + EmployerPagIbig;
    public decimal AbsenceDeduction { get; init; }
    public decimal OvertimePay { get; init; }
    public decimal PremiumWorkPay { get; init; }

    public static PayrollCalculation Calculate(PayrollAmountsInput input)
    {
        var overtimePay = Round(input.OvertimeHours.GetValueOrDefault() * input.DailyRate / 8m * 1.25m);
        var premiumWorkPay = input.PremiumWork.Sum(work => work.AdditionalPay(input.DailyRate / 8m));
        var gross = input.EarnedBasicPay + overtimePay + premiumWorkPay;
        var remitContributions = input.Cutoff == 2;
        var credit = remitContributions && input.SssApplies ? Math.Clamp(decimal.Floor((input.MonthlyBasicSalary + 250m) / 500m) * 500m, 5_000m, 35_000m) : 0m;
        var employeeSss = Round(credit * .05m);
        var employerSss = Round(credit * .10m);
        var philHealth = remitContributions && input.PhilHealthApplies ? Round(Math.Clamp(input.MonthlyBasicSalary, 10_000m, 100_000m) * .05m) : 0m;
        var employeePhilHealth = Round(philHealth / 2m);
        var fundSalary = remitContributions && input.PagIbigApplies ? Math.Min(input.MonthlyBasicSalary, 10_000m) : 0m;
        var employeePagIbig = Round(fundSalary * (fundSalary <= 1_500m ? .01m : .02m));
        var contributions = employeeSss + employeePhilHealth + employeePagIbig;
        var taxablePay = Math.Max(0, Round(gross - contributions));
        var withholding = Round(StandardWithholding(taxablePay));
        return new(gross, credit, employeeSss, employerSss, credit == 0m ? 0m : credit >= 15_000m ? 30m : 10m,
            employeePhilHealth, philHealth - employeePhilHealth, employeePagIbig, Round(fundSalary * .02m), taxablePay,
            withholding, Round(gross - contributions - withholding - input.CashAdvance - input.Shortage),
            Round(input.EarnedBasicPay / 12m))
        {
            AbsenceDeduction = input.AbsenceDeduction,
            OvertimePay = overtimePay,
            PremiumWorkPay = premiumWorkPay
        };
    }

    private static decimal StandardWithholding(decimal amount) => amount switch
    {
        >= 333_333m => 91_770.70m + (amount - 333_333m) * .35m,
        >= 83_333m => 16_770.70m + (amount - 83_333m) * .30m,
        >= 33_333m => 4_270.70m + (amount - 33_333m) * .25m,
        >= 16_667m => 937.50m + (amount - 16_667m) * .20m,
        > 10_417m => (amount - 10_417m) * .15m,
        _ => 0m
    };

    private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}

public sealed record PayrollSnapshot(PayrollInput Input, PayrollCalculation Calculation, string RulesVersion);
