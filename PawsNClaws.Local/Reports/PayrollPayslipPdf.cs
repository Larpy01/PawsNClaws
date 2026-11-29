using PdfSharp;
using PdfSharp.Drawing;
using PawsNClaws.Application.Features.Payroll;
using PawsNClaws.Local.Models;

namespace PawsNClaws.Local.Reports;

internal static class PayrollPayslipPdf
{
    internal static byte[] Render(PayrollDetails payroll)
    {
        using var document = OperationsReportPdf.CreateReadOnlyDocument("Paws N' Claws Payroll Payslip");
        var page = document.AddPage();
        page.Size = PageSize.A4;
        var calculation = payroll.Snapshot.Calculation;
        var input = payroll.Snapshot.Input;
        using (var canvas = XGraphics.FromPdfPage(page))
        {
            var heading = new XFont("Arial", 19, XFontStyleEx.Bold);
            var body = new XFont("Arial", 11);
            var bold = new XFont("Arial", 11, XFontStyleEx.Bold);
            const double margin = 44;
            var right = page.Width.Point - margin;
            var y = 50d;
            canvas.DrawString("Paws N' Claws · Payroll payslip", heading, XBrushes.Black, margin, y);
            var employee = payroll.Entry.EmployeeName;
            while (employee.Length > 1 && canvas.MeasureString(employee, bold).Width > right - margin)
                employee = employee[..^1];
            canvas.DrawString(employee, bold, XBrushes.Black, margin, y += 28);
            canvas.DrawString($"{payroll.Entry.Month:MMMM yyyy} · Cutoff {payroll.Entry.Cutoff} · {payroll.Entry.Status}", body, XBrushes.Black, margin, y += 20);
            y += 14;
            Draw("Basic pay earned", input.BasicPay);
            if (input.DaysWorked.HasValue)
            {
                canvas.DrawString($"Logbook: {input.DaysWorked} days worked, {input.DaysAbsent} unpaid absences, {input.OvertimeHours} overtime hours",
                    body, XBrushes.Black, margin, y += 22);
                Draw("Unpaid absence deduction (included in basic pay)", calculation.AbsenceDeduction);
                Draw("Overtime pay", calculation.OvertimePay);
            }
            if (input.TaxableEarnings != 0) Draw("Other taxable earnings", input.TaxableEarnings);
            if (input.ExemptEarnings != 0) Draw("Tax-exempt earnings", input.ExemptEarnings);
            if (input.PremiumWork.Count > 0) Draw("Additional holiday or rest-day pay", calculation.PremiumWorkPay);
            Draw("Gross pay", calculation.Gross, true);
            y += 10;
            Draw("SSS employee share (including MPF where applicable)", calculation.EmployeeSss);
            Draw("PhilHealth employee share", calculation.EmployeePhilHealth);
            Draw("Pag-IBIG employee share", calculation.EmployeePagIbig);
            Draw("Withholding tax", calculation.Withholding);
            Draw("Cash advance repayment", input.CashAdvance);
            Draw("Cash shortage deduction", input.Shortage);
            Draw("Net pay", calculation.NetPay, true);
            y += 10;
            Draw("Employer contributions (outside employee deductions)", calculation.EmployerContributions);
            Draw("Estimated 13th-month accrual (outside net pay)", calculation.ThirteenthMonthAccrual);
            canvas.DrawString($"Calculation schedule: {payroll.Snapshot.RulesVersion}", body, XBrushes.Black, margin, y += 26);

            void Draw(string label, decimal amount, bool emphasize = false)
            {
                y += 22;
                var font = emphasize ? bold : body;
                var value = PhilippineMoney.Format(amount);
                canvas.DrawString(label, font, XBrushes.Black, margin, y);
                canvas.DrawString(value, font, XBrushes.Black, right - canvas.MeasureString(value, font).Width, y);
                canvas.DrawLine(XPens.Gainsboro, margin, y + 6, right, y + 6);
            }
        }
        using var output = new MemoryStream();
        document.Save(output, closeStream: false);
        return output.ToArray();
    }
}
