using System.Globalization;
using System.Security.Cryptography;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PawsNClaws.Local.Models;

namespace PawsNClaws.Local.Reports;

internal static class OperationsReportPdf
{
    static OperationsReportPdf()
    {
        GlobalFontSettings.UseWindowsFontsUnderWindows = true;
    }

    internal static byte[] Render(OperationsReportPage report, bool includeCharts)
    {
        using var document = CreateReadOnlyDocument("Paws N' Claws Operations Report");

        var dates = report.FirstDay == report.LastDay
            ? $"{report.FirstDay:yyyy-MM-dd}"
            : $"{report.FirstDay:yyyy-MM-dd} to {report.LastDay:yyyy-MM-dd}";
        var page = document.AddPage();
        page.Size = PageSize.A4;
        using (var canvas = XGraphics.FromPdfPage(page))
        {
            var title = new XFont("Arial", 24, XFontStyleEx.Bold);
            var heading = new XFont("Arial", 12, XFontStyleEx.Bold);
            var body = new XFont("Arial", 10);
            var ink = new XSolidBrush(XColor.FromArgb(32, 48, 57));
            var accent = new XSolidBrush(XColor.FromArgb(22, 97, 91));
            const double margin = 44;
            var width = page.Width.Point - 2 * margin;
            var y = 48d;

            canvas.DrawString("Paws N' Claws", heading, accent, margin, y);
            canvas.DrawString("Operations report", title, ink, margin, y += 30);
            canvas.DrawString($"{dates} | Philippine time", body, ink, margin, y += 22);

            foreach (var section in report.Sections)
                DrawSection(section.Title, section.Metrics);

            void DrawSection(string label, IEnumerable<ReportMetric> rows)
            {
                y += 30;
                canvas.DrawString(label, heading, accent, margin, y);
                foreach (var row in rows)
                {
                    var value = report.FormatMetric(row, CultureInfo.InvariantCulture);
                    y += 18;
                    canvas.DrawString(row.Label, body, ink, margin, y);
                    canvas.DrawString(value, body, ink, margin + width - canvas.MeasureString(value, body).Width, y);
                    canvas.DrawLine(XPens.Gainsboro, margin, y + 5, margin + width, y + 5);
                }
            }
        }
        if (includeCharts)
        {
            foreach (var section in report.Sections)
                DrawChartsPage(document, section, dates);
        }

        using var output = new MemoryStream();
        document.Save(output, closeStream: false);
        return output.ToArray();
    }

    private static void DrawChartsPage(PdfDocument document, OperationsReportSection section, string dates)
    {
        var page = document.AddPage();
        page.Size = PageSize.A4;
        using var canvas = XGraphics.FromPdfPage(page);
        var title = new XFont("Arial", 18, XFontStyleEx.Bold);
        var heading = new XFont("Arial", 13, XFontStyleEx.Bold);
        var body = new XFont("Arial", 10);
        var ink = new XSolidBrush(XColor.FromArgb(32, 48, 57));
        var accent = new XSolidBrush(XColor.FromArgb(22, 97, 91));
        var track = new XSolidBrush(XColor.FromArgb(225, 233, 232));
        const double margin = 44;
        var width = page.Width.Point - 2 * margin;
        var y = 48d;

        canvas.DrawString(section.Title, title, ink, margin, y);
        canvas.DrawString($"{dates} | Philippine time", body, ink, margin, y += 22);

        foreach (var chart in section.Charts)
        {
            canvas.DrawString(chart.Title, heading, accent, margin, y += 36);
            var max = chart.MaximumMagnitude;
            if (max == 0)
            {
                canvas.DrawString("No activity recorded in this date range.", body, ink, margin, y += 20);
                continue;
            }

            var signed = chart.HasNegativeValues;
            var zero = signed ? margin + width / 2 : margin;
            if (signed)
                canvas.DrawString("Negative values extend left of zero.", body, ink, margin, y += 20);

            foreach (var bar in chart.Bars)
            {
                var value = chart.Currency
                    ? $"PHP {bar.Value.ToString("N2", CultureInfo.InvariantCulture)}"
                    : bar.Value.ToString("N0", CultureInfo.InvariantCulture);
                y += 24;
                canvas.DrawString(bar.Label, body, ink, margin, y);
                canvas.DrawString(value, body, ink, margin + width - canvas.MeasureString(value, body).Width, y);
                canvas.DrawRectangle(track, margin, y + 5, width, 7);
                if (bar.Value != 0)
                {
                    var barWidth = (double)(Math.Abs(bar.Value) / max) * (signed ? width / 2 : width);
                    canvas.DrawRectangle(accent, bar.Value < 0 ? zero - barWidth : zero, y + 5, barWidth, 7);
                }
                if (signed)
                    canvas.DrawLine(XPens.DimGray, zero, y + 4, zero, y + 13);
                y += 10;
            }
        }
    }

    internal static PdfDocument CreateReadOnlyDocument(string title)
    {
        var document = new PdfDocument();
        document.Info.Title = title;
        document.Info.Author = "Paws N' Claws";
        document.SecuritySettings.OwnerPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        document.SecuritySettings.PermitModifyDocument = false;
        document.SecuritySettings.PermitAnnotations = false;
        document.SecuritySettings.PermitFormsFill = false;
        document.SecuritySettings.PermitAssembleDocument = false;
        return document;
    }
}
