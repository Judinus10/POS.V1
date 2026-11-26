using System.Text.Json;
using Xpos.Infrastructure;
using Xpos.UI.Models;

var folder = Path.Combine(Path.GetTempPath(), "xpos-foundation-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
try
{
    var original = new PosDocument();
    original.Set("products", new ProductCatalog([], []));
    original.Set("unknown-future-section", new[] { 1, 2, 3 });
    var path = Path.Combine(folder, "pos-data.json");
    var legacy = JsonSerializer.Serialize(original);
    File.WriteAllText(path, legacy);
    var store = new SqlitePosStore(folder);
    Check(store.Read(d => d.Contains("products")), "Legacy catalog missing");
    Check(store.Read(d => d.Get("unknown-future-section", () => Array.Empty<int>())).SequenceEqual(new[] {1,2,3}), "Unknown section lost");
    store.Update(d => { d.Set("counter", 0); return true; });
    var before = store.Revision;
    try
    {
        store.Update<bool>(d => { d.Set("counter", -1); d.Set("rollback-marker", true); throw new InvalidOperationException("Intentional rollback"); });
    }
    catch (InvalidOperationException e) when (e.Message == "Intentional rollback") { }
    Check(store.Revision == before && store.Read(d => d.Get("counter", () => -2)) == 0 && !store.Read(d => d.Contains("rollback-marker")), "Failed operation was not rolled back");
    var reopened = new SqlitePosStore(folder);
    Parallel.For(0, 20, i => (i % 2 == 0 ? store : reopened).Update(d => { d.Set("counter", d.Get("counter", () => 0) + 1); return true; }));
    Check(reopened.Read(d => d.Get("counter", () => -1)) == 20, "Concurrent write lost");
    Check(reopened.Revision == before + 20, "Revision mismatch");
    Check(File.ReadAllText(path) == legacy, "Original JSON was modified");
    var clean = new SqlitePosStore(Path.Combine(folder, "clean"), importLegacy: false);
    Check(!clean.Read(d => d.Contains("products")), "Clean database must be empty");
    Console.WriteLine("Foundation checks passed.");
}
finally
{
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    Directory.Delete(folder, recursive: true);
}
static void Check(bool result, string message) { if (!result) throw new Exception(message); }
