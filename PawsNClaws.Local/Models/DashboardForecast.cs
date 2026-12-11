using PawsNClaws.Application.Features.Reports;

namespace PawsNClaws.Local.Models;

public sealed record DashboardForecastPoint(DateOnly Date, decimal Value);

public sealed record DashboardForecast(string Key, string Title, string Unit, bool Currency,
    IReadOnlyList<DashboardForecastPoint> History, IReadOnlyList<DashboardForecastPoint> Outlook)
{
    public string Summary => Outlook.Count == 0
        ? "No activity in the completed days used for this estimate."
        : $"About {Format(Outlook[0].Value)}{(Currency ? "" : $" {Unit}")} per day over the next {Outlook.Count} days.";

    public string Format(decimal value) => Currency ? PhilippineMoney.Format(value) : value.ToString("0.#");

    public static DashboardForecast Create(string key, string title, string unit,
        IReadOnlyList<DashboardForecastDay> days, DateOnly today, Func<DashboardForecastDay, decimal> select,
        bool currency = false)
    {
        var history = days.Select(day => new DashboardForecastPoint(day.Date, select(day))).ToArray();
        var outlook = Array.Empty<DashboardForecastPoint>();
        if (history.Any(point => point.Value != 0))
        {
            var baseline = Math.Round(history.Average(point => point.Value), currency ? 2 : 1,
                MidpointRounding.AwayFromZero);
            outlook = Enumerable.Range(1, 3)
                .Select(offset => new DashboardForecastPoint(today.AddDays(offset), baseline)).ToArray();
        }

        return new(key, title, unit, currency, history, outlook);
    }
}
