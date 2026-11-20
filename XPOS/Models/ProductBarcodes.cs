using System.Security.Cryptography;
using ZXing;
using ZXing.Common;

namespace Xpos.UI.Models;

internal static class ProductBarcodes
{
    public static string Generate(IEnumerable<string> existing)
    {
        var used = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var value = "XPOS" + RandomNumberGenerator.GetInt32(1_000_000).ToString("D6") + RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
            if (!used.Contains(value)) return value;
        }
        throw new InvalidOperationException("Could not allocate a unique barcode. Try again.");
    }

    // Preserve legacy Code 128 identifiers. Thirteen digits are explicitly EAN-13.
    public static string? Validate(string code)
    {
        if (code.Length == 0) return null;
        if (code.Length > 48 || code.Any(c => c < 32 || c > 126)) return "Use 1–48 printable ASCII characters for Code 128.";
        if (IsEan(code))
        {
            var sum = Enumerable.Range(0, 12).Sum(i => (code[i] - '0') * (i % 2 == 0 ? 1 : 3));
            if ((10 - sum % 10) % 10 != code[12] - '0') return "Invalid EAN-13 check digit. Check the manufacturer barcode.";
        }
        return null;
    }
    public static bool IsEan(string code) => code.Length == 13 && code.All(c => c is >= '0' and <= '9');
    public static BitMatrix Encode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) throw new ArgumentException("This product has no barcode.");
        if (Validate(code) is string error) throw new ArgumentException(error);
        return new MultiFormatWriter().encode(code, IsEan(code) ? BarcodeFormat.EAN_13 : BarcodeFormat.CODE_128,
            0, 1, new Dictionary<EncodeHintType, object> { [EncodeHintType.MARGIN] = 24 });
    }
}

internal sealed record BarcodeLabelSettings
{
    public string Printer { get; init; } = "";
    public double Width { get; init; } = 50;
    public double Height { get; init; } = 30;
    public bool Landscape { get; init; }
    public bool Name { get; init; } = true;
    public bool Price { get; init; } = true;
    public bool Sku { get; init; }
    public bool Number { get; init; } = true;
}
