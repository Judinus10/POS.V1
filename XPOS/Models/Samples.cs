namespace Xpos.UI.Models;
public record Product(string Barcode, string Name, string Category, decimal Price);
public record Sale(string Receipt, string Time, string Payment, decimal Total);
public static class Samples
{
    public static List<Product> Products { get; } = [
        new("10001","Fresh milk 1L","Dairy",520m),
        new("10002","White bread","Bakery",220m),
        new("10003","Rice 1kg","Grocery",280m),
        new("10004","Tea 100g","Grocery",450m)];
    public static Sale[] Sales { get; } = [
        new("RCP-001248","10:42 AM","Card",2580m),
        new("RCP-001247","10:28 AM","Cash",1245m),
        new("RCP-001246","10:15 AM","Card",5320m)];
}
