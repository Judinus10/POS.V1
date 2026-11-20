namespace Xpos.UI.Models;

internal record ReportSaleLine(Guid? ProductId, string Barcode, string Name, string Category, decimal Quantity, decimal Net,
    DateTimeOffset At, string Operator, string Payment);
internal static class SaleJournal
{
    internal static ReportSaleLine[] Lines(CompletedReceipt[] receipts) => receipts.SelectMany(receipt =>
    {
        var priced = receipt.Pricing; var remaining = priced.BillDiscount; var afterItems = priced.Lines.Sum(p => p.FinalLineTotal); var remainingBase = afterItems;
        return priced.Lines.Select((line, index) =>
        {
            var share = index == priced.Lines.Length - 1 ? remaining : Math.Min(remaining,
                Math.Min(line.FinalLineTotal, remainingBase == 0 ? 0 : PricingEngine.Money(remaining * line.FinalLineTotal / remainingBase)));
            remaining -= share; remainingBase -= line.FinalLineTotal;
            return new ReportSaleLine(line.ProductId, line.Barcode, line.Name, line.Category, line.Quantity,
                priced.EngineVersion >= 2 ? priced.Payable.Single(a => a.LineKey == line.Key).Amount : line.FinalLineTotal - share, receipt.At, receipt.Operator, receipt.Payment);
        }).ToArray();
    }).ToArray();
}
