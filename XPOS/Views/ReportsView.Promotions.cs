using Xpos.UI.Models;
using Xpos.UI.Controls;
namespace Xpos.UI.Views;
public sealed partial class ReportsView
{
    private bool actualReport;
    private CompletedReceipt[] completed = [];
    private bool LoadCompletedReport()
    {
        try
        {
            var journal = PromotionStore.Receipts(); actualReport = journal.Length > 0;
            if (!actualReport) return false;
            completed = journal.Where(r => r.At.Date >= start.Date && r.At.Date <= end.Date &&
                (payment.SelectedIndex <= 0 || r.Payment == payment.SelectedItem as string)).ToArray();
            report = completed.GroupBy(r => r.Payment).Select(g => new Payment(g.Key, g.Count(), g.Sum(r => r.Pricing.Total),
                g.Sum(r => r.Pricing.Discount), 0, g.Key == "Cash" ? "#165E08" : g.Key == "Card" ? "#70C907" : "#C4F4A7")).ToArray();
            return true;
        }
        catch (Exception error) { actualReport = true; completed = []; report = []; Ui.Notice("Completed sales report could not load: " + error.Message); return true; }
    }
    private string[][] ActualBreakdown(decimal net)
    {
        var lines = SaleJournal.Lines(completed);
        return selectedReport switch
        {
            1 => lines.GroupBy(l => l.ProductId?.ToString() ?? l.Barcode).OrderByDescending(g => g.Sum(l => l.Quantity)).Select(g => new[] { g.First().Name, g.Sum(l => l.Quantity).ToString(), Number(g.Sum(l => l.Net)) }).ToArray(),
            2 => lines.GroupBy(l => l.Category).Select(g => new[] { g.Key, Share(g.Sum(l => l.Net), net), Number(g.Sum(l => l.Net)) }).ToArray(),
            3 => completed.GroupBy(r => r.At.Date).OrderBy(g => g.Key).Select(g => new[] { g.Key.ToString("dd MMM yyyy"), g.Count().ToString(), Number(g.Sum(r => r.Pricing.Total)) }).ToArray(),
            _ => completed.GroupBy(r => r.Operator).Select(g => new[] { g.Key, g.Count().ToString(), Number(g.Sum(r => r.Pricing.Total)) }).ToArray()
        };
    }
}
