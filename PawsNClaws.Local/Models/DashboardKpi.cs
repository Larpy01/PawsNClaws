using System.Globalization;

namespace PawsNClaws.Local.Models;

public sealed record DashboardKpi(string Label, string Value, string Indicator, string Period)
{
    public static DashboardKpi Compare(string label, string value, decimal current, decimal previous, string period)
    {
        var indicator = previous == 0
            ? current == 0 ? "No activity" : "No prior baseline"
            : ((current - previous) / previous).ToString("+0.00%;-0.00%;0.00%", CultureInfo.InvariantCulture);
        return new(label, value, indicator, period);
    }
}
