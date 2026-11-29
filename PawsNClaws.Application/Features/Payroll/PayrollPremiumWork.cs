using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace PawsNClaws.Application.Features.Payroll;

public enum PayrollPremiumDay
{
    [Display(Name = "Scheduled rest day")] RestDay = 1,
    [Display(Name = "Special non-working day")] SpecialNonWorkingDay,
    [Display(Name = "Special non-working day on a rest day")] SpecialNonWorkingRestDay,
    [Display(Name = "Regular holiday")] RegularHoliday,
    [Display(Name = "Regular holiday on a rest day")] RegularHolidayRestDay
}

public sealed class PayrollPremiumWork
{
    [Required]
    public DateOnly? Date { get; set; }
    [Required, EnumDataType(typeof(PayrollPremiumDay)), Display(Name = "Day type")]
    public PayrollPremiumDay? DayType { get; set; }
    [Required, Range(typeof(decimal), "0.01", "24"), Display(Name = "Hours worked")]
    public decimal? Hours { get; set; }
    // Preserve the choice recorded by older payroll snapshots.
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? BasicPayIncluded { get; private set; }

    internal decimal AdditionalPay(decimal hourlyRate)
    {
        var multiplier = DayType switch
        {
            PayrollPremiumDay.RestDay or PayrollPremiumDay.SpecialNonWorkingDay => 1.30m,
            PayrollPremiumDay.SpecialNonWorkingRestDay => 1.50m,
            PayrollPremiumDay.RegularHoliday => 2m,
            PayrollPremiumDay.RegularHolidayRestDay => 2.60m,
            _ => 0m
        };
        var hours = Hours.GetValueOrDefault();
        var regularHours = Math.Min(hours, 8m);
        var overtimeHours = Math.Max(0m, hours - 8m);
        // Monthly cutoff pay already includes the base for holiday dates.
        var basicPayCredit = DayType == PayrollPremiumDay.RestDay ? 0m : regularHours;
        return decimal.Round(hourlyRate * (regularHours * multiplier + overtimeHours * multiplier * 1.30m - basicPayCredit),
            2, MidpointRounding.AwayFromZero);
    }
}
