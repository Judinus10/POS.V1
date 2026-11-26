using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Xpos.UI.Models;

namespace Xpos.Infrastructure;

// Relational catalog adapter. All operations run on the caller's existing transaction.
// Exact decimal values are stored as invariant TEXT, not floating point SQLite REAL.
internal sealed class InventoryTablesStore(PosDatabase db)
{
    private DbCommand Command(string sql, params object?[] values)
    {
        var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction() ?? throw new InvalidOperationException("Inventory transaction required.");
        command.CommandText = sql;
        for (var i = 0; i < values.Length; i++) { var p = command.CreateParameter(); p.ParameterName = "$p" + i; p.Value = values[i] ?? DBNull.Value; command.Parameters.Add(p); }
        return command;
    }
    private void Run(string sql, params object?[] values) { using var cmd = Command(sql, values); cmd.ExecuteNonQuery(); }
    private List<T> Query<T>(string sql, Func<DbDataReader,T> map)
    { using var cmd = Command(sql); using var reader = cmd.ExecuteReader(); var result = new List<T>(); while (reader.Read()) result.Add(map(reader)); return result; }
    private static string Id(Guid value) => value.ToString("D");
    private static string Money(decimal value) => value.ToString(CultureInfo.InvariantCulture);
    private static decimal Amount(DbDataReader r,int i) => decimal.Parse(r.GetString(i), NumberStyles.Number, CultureInfo.InvariantCulture);
    private static string? Optional(DbDataReader r,int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static string Key(string value) => value.Trim().ToUpperInvariant();
    internal ProductCatalog? Read()
    {
        var revisions = Query("SELECT revision FROM inventory_catalog WHERE id=1", r=>r.GetInt64(0));
        if (revisions.Count==0) return null;
        var categories = Query("SELECT name FROM product_categories WHERE position IS NOT NULL ORDER BY position", r=>r.GetString(0));
        var products = Query("""
            SELECT p.id,p.name,COALESCE(b.code,''),p.sku,p.category,p.unit,p.cost,p.price,p.stock,p.active,p.photo,p.image_path,p.track_inventory,p.minimum_stock,a.code
            FROM products p LEFT JOIN product_barcodes b ON b.product_id=p.id AND b.kind=0
            LEFT JOIN product_barcodes a ON a.product_id=p.id AND a.kind=1 ORDER BY p.position
            """,r=>new ProductRecord(r.GetString(1),r.GetString(2),r.GetString(3),r.GetString(4),r.GetString(5),Amount(r,6),Amount(r,7),Amount(r,8),r.GetInt64(9)!=0,r.GetInt32(10))
            { Id=Guid.Parse(r.GetString(0)), ImagePath=Optional(r,11), TrackInventory=r.GetInt64(12)!=0, MinimumStock=r.GetInt32(13), CheckoutBarcode=Optional(r,14) });
        var movements=Query("SELECT id,product_id,at,operation,quantity_change,previous_stock,new_stock,reason,reference,actor,operation_id FROM stock_movements ORDER BY position",
            r=>new StockMovement(Guid.Parse(r.GetString(0)),Guid.Parse(r.GetString(1)),DateTimeOffset.ParseExact(r.GetString(2),"O",CultureInfo.InvariantCulture),r.GetString(3),Amount(r,4),Amount(r,5),Amount(r,6),r.GetString(7),r.GetString(8),r.GetString(9),Guid.Parse(r.GetString(10))));
        return new ProductCatalog(products.ToArray(),categories.ToArray()) { Revision=revisions[0],Movements=movements.ToArray() };
    }
    internal void Save(ProductCatalog next, ProductCatalog? previous)
    {
        if (next.Products==null || next.Categories==null || next.Movements==null || next.Revision<0) throw new InvalidOperationException("Invalid inventory catalog.");
        var prior = previous?.Products.ToDictionary(p=>p.Id) ?? new Dictionary<Guid,ProductRecord>();
        var ids=next.Products.Select(p=>p.Id).ToHashSet();
        if (ids.Count!=next.Products.Length || ids.Contains(Guid.Empty) || prior.Keys.Any(id=>!ids.Contains(id))) throw new InvalidOperationException("Product IDs must be unique; deactivate products rather than deleting them.");
        var oldMoves=previous?.Movements ?? [];
        if (next.Movements.Length<oldMoves.Length || !next.Movements.Take(oldMoves.Length).SequenceEqual(oldMoves)) throw new InvalidOperationException("Stock history is append-only.");
        if (previous!=null && next.Revision<previous.Revision) throw new InvalidOperationException("Catalog revision cannot move backwards.");
        foreach (var p in next.Products)
        {
            if (string.IsNullOrWhiteSpace(p.Name) || string.IsNullOrWhiteSpace(p.Category) || string.IsNullOrWhiteSpace(p.Unit) || p.Barcode==null || p.Sku==null || p.Stock<0 || p.Cost<0 || p.Price<0 || p.MinimumStock<0) throw new InvalidOperationException("Invalid product: "+p.Name);
            if (!prior.TryGetValue(p.Id,out var oldUnit) || oldUnit.Unit!=p.Unit) Run("INSERT OR IGNORE INTO product_units(name) VALUES($p0)",p.Unit);
        }
        if(previous==null || !next.Categories.SequenceEqual(previous.Categories)) Run("UPDATE product_categories SET position=NULL WHERE position IS NOT NULL");
        var previousNames=(previous==null ? Enumerable.Empty<string>() : previous.Products.Select(p=>p.Category).Concat(previous.Categories)).ToHashSet(StringComparer.Ordinal);
        foreach (var name in next.Products.Select(p=>p.Category).Concat(next.Categories).Distinct(StringComparer.Ordinal).Where(n=>!previousNames.Contains(n)))
        { if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Empty category."); Run("INSERT OR IGNORE INTO product_categories(name) VALUES($p0)",name); }
        if(previous==null || !next.Categories.SequenceEqual(previous.Categories)) for(var i=0;i<next.Categories.Length;i++) Run("UPDATE product_categories SET position=$p0 WHERE name=$p1",i,next.Categories[i]);
        var changed=next.Products.Where(p=>!prior.TryGetValue(p.Id,out var old) || old!=p).ToArray();
        foreach(var p in changed) { Run("DELETE FROM product_barcodes WHERE product_id=$p0",Id(p.Id)); Run("UPDATE products SET sku_key=NULL WHERE id=$p0",Id(p.Id)); }
        for(var i=0;i<next.Products.Length;i++)
        {
            var p=next.Products[i];
            if(prior.TryGetValue(p.Id,out var old) && old==p)
            { if(previous!.Products.Length<=i || previous.Products[i].Id!=p.Id) Run("UPDATE products SET position=$p0 WHERE id=$p1",i,Id(p.Id)); continue; }
            Run("""
                INSERT INTO products(id,position,name,sku,sku_key,category,unit,cost,price,stock,active,photo,image_path,track_inventory,minimum_stock)
                VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7,$p8,$p9,$p10,$p11,$p12,$p13,$p14)
                ON CONFLICT(id) DO UPDATE SET position=excluded.position,name=excluded.name,sku=excluded.sku,sku_key=excluded.sku_key,category=excluded.category,unit=excluded.unit,cost=excluded.cost,price=excluded.price,stock=excluded.stock,active=excluded.active,photo=excluded.photo,image_path=excluded.image_path,track_inventory=excluded.track_inventory,minimum_stock=excluded.minimum_stock
                """,Id(p.Id),i,p.Name,p.Sku,string.IsNullOrWhiteSpace(p.Sku)?null:Key(p.Sku),p.Category,p.Unit,Money(p.Cost),Money(p.Price),Money(p.Stock),p.Active?1:0,p.Photo,p.ImagePath,p.TrackInventory?1:0,p.MinimumStock);
            if(!string.IsNullOrEmpty(p.Barcode)) Run("INSERT INTO product_barcodes VALUES($p0,0,$p1,$p2)",Id(p.Id),p.Barcode,Key(p.Barcode));
            if(p.CheckoutBarcode!=null) Run("INSERT INTO product_barcodes VALUES($p0,1,$p1,$p2)",Id(p.Id),p.CheckoutBarcode,Key(p.CheckoutBarcode));
        }
        for(var i=oldMoves.Length;i<next.Movements.Length;i++)
        {
            var m=next.Movements[i];
            if(m.Id==Guid.Empty || !ids.Contains(m.ProductId) || m.PreviousStock<0 || m.NewStock<0 || m.NewStock-m.PreviousStock!=m.QuantityChange) throw new InvalidOperationException("Invalid stock movement.");
            Run("INSERT INTO stock_movements VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7,$p8,$p9,$p10,$p11)",Id(m.Id),i,Id(m.ProductId),m.At.ToString("O",CultureInfo.InvariantCulture),m.Operation,Money(m.QuantityChange),Money(m.PreviousStock),Money(m.NewStock),m.Reason,m.Reference,m.Operator,Id(m.OperationId));
        }
        Run("DELETE FROM product_categories WHERE position IS NULL AND NOT EXISTS (SELECT 1 FROM products WHERE category=product_categories.name)");
        Run("INSERT INTO inventory_catalog VALUES(1,$p0) ON CONFLICT(id) DO UPDATE SET revision=excluded.revision",next.Revision);
    }
}
