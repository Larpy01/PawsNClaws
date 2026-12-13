using System.Globalization;
using PawsNClaws.Application.Features.Reports;

namespace PawsNClaws.Local.Models;

public sealed record ReportMetric(string Label, decimal? Value, string Unit);

public enum OperationsReportType { SalesAndDrawer, RetailPayments, ShopActivity }

public sealed record OperationsReportForm(DateOnly From, DateOnly To, OperationsReportType? ReportType, OperationsReportPage? Result);

public sealed record OperationsReportChart(string Title, IReadOnlyList<(string Label, decimal Value)> Bars, bool Currency = false)
{
    public decimal MaximumMagnitude => Bars.Max(bar => Math.Abs(bar.Value));
    public bool HasNegativeValues => Bars.Any(bar => bar.Value < 0);
}

public sealed record OperationsReportSection(string Title, string? Description, IEnumerable<ReportMetric> Metrics,
    IReadOnlyList<OperationsReportChart> Charts);

public sealed record OperationsReportPage(DateOnly Date, bool Monthly, DateOnly FirstDay, DateOnly LastDay,
    OperationsReport Report, OperationsReportType? ReportType = null)
{
    public IEnumerable<OperationsReportSection> Sections
    {
        get
        {
            if (ReportType is null or OperationsReportType.SalesAndDrawer)
                yield return new("Sales, payments, and drawer variances",
                    "Grooming bills and cash received are tracked separately. Deposits show the amount verified in this period. Retail refunds appear on the date they were recorded.",
                    Money,
                    [
                        new("Cash drawer variances",
                            [("Shortages", Report.CashShortages), ("Overages", Report.CashOverages)], Currency: true),
                        new("Grooming bills and payments",
                            [("Grooming billed", Report.GroomingBilled), ("Grooming cash received", Report.GroomingCashReceived),
                             ("Verified home-service deposits", Report.VerifiedDeposits)], Currency: true)
                    ]);

            if (ReportType is null or OperationsReportType.RetailPayments)
                yield return new("Retail sales and refunds by payment method",
                    "Use the online totals to reconcile retail transfers. Grooming cash and verified deposits are in Sales, payments, and drawer variances.",
                    RetailPayments,
                    [
                        new("Cash and online payment activity",
                            [("Cash sales", Report.CashRetail.Sales), ("Cash refunds", Report.CashRetail.Refunds),
                             ("Online sales", Report.OnlineRetail.Sales), ("Online refunds", Report.OnlineRetail.Refunds)], Currency: true),
                        new("Net retail by payment method",
                            [("Net cash retail", Report.CashRetail.Net), ("Net online retail", Report.OnlineRetail.Net)], Currency: true)
                    ]);

            if (ReportType is null or OperationsReportType.ShopActivity)
                yield return new("Shop activity", null, Activity,
                    [
                        new("Recorded shop activity",
                            [("Retail sales", Report.RetailSales), ("Retail refunds", Report.RetailRefunds),
                             ("Grooming check-ins", Report.GroomingCheckIns), ("Pet pickups", Report.GroomingPickups),
                             ("Walk-ins added", Report.WalkIns)]),
                        new("Appointments and walk-ins",
                            [("In-shop appointments scheduled", Report.Appointments), ("Cancelled in-shop appointments", Report.CancelledAppointments),
                             ("Walk-ins added", Report.WalkIns), ("Walk-ins called", Report.WalkInsCalled)])
                    ]);
        }
    }

    public IEnumerable<ReportMetric> Money =>
    [
        new("Retail sales before refunds", Report.RetailGross, "PHP"),
        new("Retail refunds recorded", Report.RetailRefundAmount, "PHP"),
        new("Retail sales less refunds recorded", Report.RetailGross - Report.RetailRefundAmount, "PHP"),
        new("Retail VAT recorded on sales", Report.RetailVat, "PHP"),
        new("Retail VAT recorded on refunds", Report.RefundedRetailVat, "PHP"),
        new("Retail VAT less refunds recorded", Report.RetailVat - Report.RefundedRetailVat, "PHP"),
        new("Grooming billed", Report.GroomingBilled, "PHP"),
        new("Grooming cash received", Report.GroomingCashReceived, "PHP"),
        new("Verified home-service deposits", Report.VerifiedDeposits, "PHP"),
        new("Outstanding grooming balance at period end", Report.Outstanding, "PHP"),
        new("Cash drawer shortages", Report.CashShortages, "PHP"),
        new("Cash drawer overages", Report.CashOverages, "PHP")
    ];

    public IEnumerable<ReportMetric> RetailPayments =>
    [
        new("Cash sales", Report.CashRetail.Sales, "PHP"),
        new("Cash refunds", Report.CashRetail.Refunds, "PHP"),
        new("Net cash retail", Report.CashRetail.Net, "PHP"),
        new("Online sales", Report.OnlineRetail.Sales, "PHP"),
        new("Online refunds", Report.OnlineRetail.Refunds, "PHP"),
        new("Net online retail", Report.OnlineRetail.Net, "PHP")
    ];

    public IEnumerable<ReportMetric> Activity =>
    [
        new("Retail sales", Report.RetailSales, "count"),
        new("Retail refunds", Report.RetailRefunds, "count"),
        new("Retail sales without saved VAT details", Report.RetailSalesWithoutTaxSnapshot, "count"),
        new("Retail refunds without saved VAT details", Report.RetailRefundsWithoutTaxSnapshot, "count"),
        new("Grooming bills issued", Report.GroomingBills, "count"),
        new("Cash shifts closed", Report.CashShiftsClosed, "count"),
        new("Grooming check-ins", Report.GroomingCheckIns, "count"),
        new("Pet pickups", Report.GroomingPickups, "count"),
        new("Walk-ins added", Report.WalkIns, "count"),
        new("Walk-ins called", Report.WalkInsCalled, "count"),
        new("Average time from arrival to call", Report.AverageWaitMinutes, "minutes"),
        new("In-shop appointments scheduled for this period", Report.Appointments, "count"),
        new("Cancelled in-shop appointments for this period", Report.CancelledAppointments, "count"),
        new("Inventory movements", Report.StockMovements, "count")
    ];

    public string FormatMetric(ReportMetric metric, CultureInfo culture) => metric.Unit switch
    {
        "PHP" => $"PHP {metric.Value?.ToString("N2", culture)}",
        "minutes" when metric.Value.HasValue => $"{metric.Value.Value.ToString("0.#", culture)} min",
        "minutes" => "No calls recorded",
        _ => metric.Value?.ToString("N0", culture) ?? ""
    };
}
