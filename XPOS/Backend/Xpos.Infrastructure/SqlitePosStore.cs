using System.Data;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xpos.UI.Models;

namespace Xpos.Infrastructure;

public sealed class SqlitePosStore : IPosStore
{
    private readonly DbContextOptions<PosDatabase> options;
    public string DirectoryPath { get; }
    public string DatabasePath { get; }
    public SqlitePosStore(string directory, bool importLegacy = true)
    {
        DirectoryPath = Path.GetFullPath(directory);
        DatabasePath = Path.Combine(DirectoryPath, "pos-data.sqlite3");
        Directory.CreateDirectory(DirectoryPath);
        var connection = new SqliteConnectionStringBuilder { DataSource = DatabasePath, DefaultTimeout = 15, ForeignKeys = true };
        options = new DbContextOptionsBuilder<PosDatabase>().UseSqlite(connection.ToString()).Options;
        Execute(() =>
        {
            using var db = Open();
            db.Database.Migrate();
            db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
            using var tx = db.Database.BeginTransaction(IsolationLevel.Serializable);
            var state = db.State.Single(s => s.Id == 1);
            if (!state.Imported)
            {
                if (db.Sections.Any()) throw new IOException("Unmarked SQLite data exists; refusing to overwrite it.");
                if (importLegacy)
                {
                    var legacy = LoadLegacy();
                    foreach (var section in legacy.Sections)
                        db.Sections.Add(new PosSection { Name = section.Key, Payload = section.Value.GetRawText() });
                    state.Revision = legacy.Sections.Count > 0 ? 1 : 0;
                }
                state.Imported = true;
                db.SaveChanges();
            }
            // Upgrade legacy JSON only once, in the same transaction as the relational insert.
            var oldCatalog = db.Sections.SingleOrDefault(s => s.Name == "products");
            if (oldCatalog != null)
            {
                var tables = new InventoryTablesStore(db);
                if (tables.Read() != null) throw new IOException("Both legacy and relational inventory exist. Restore a consistent backup.");
                var catalog = JsonSerializer.Deserialize<ProductCatalog>(oldCatalog.Payload) ?? throw new JsonException("Missing legacy catalog.");
                tables.Save(catalog, null);
                db.Sections.Remove(oldCatalog);
                state.Revision = checked(state.Revision + 1);
                db.SaveChanges();
            }
            tx.Commit();
            return true;
        });
    }
    private PosDatabase Open() => new(options);
    public long Revision => Execute(() =>
    {
        using var db = Open(); return db.State.AsNoTracking().Single(s => s.Id == 1).Revision;
    });
    public T Read<T>(Func<PosDocument, T> read) => Execute(() =>
    {
        using var db = Open();
        using var tx = db.Database.BeginTransaction(IsolationLevel.Serializable);
        var doc = Load(db.Sections.AsNoTracking().ToArray());
        var catalog = new InventoryTablesStore(db).Read();
        if (catalog != null) doc.Sections.Add("products", JsonSerializer.SerializeToElement(catalog));
        var result = read(doc);
        tx.Commit();
        return result;
    });
    public T Update<T>(Func<PosDocument, T> change) => Execute(() =>
    {
        using var db = Open();
        // Microsoft.Data.Sqlite starts an immediate transaction for Serializable.
        // The read and all resulting writes occur under the same writer lock.
        using var tx = db.Database.BeginTransaction(IsolationLevel.Serializable);
        var rows = db.Sections.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var doc = Load(rows.Values);
        var tables = new InventoryTablesStore(db);
        var catalog = tables.Read();
        if (catalog != null) doc.Sections.Add("products", JsonSerializer.SerializeToElement(catalog));
        var result = change(doc);
        if (doc.IsDirty)
        {
            if (doc.Contains("products"))
            {
                var next = doc.Get("products", () => new ProductCatalog([], []));
                // Avoid touching inventory rows for unrelated updates.
                if (catalog == null || doc.Sections["products"].GetRawText() != JsonSerializer.Serialize(catalog)) tables.Save(next, catalog);
            }
            else if (catalog != null) throw new InvalidOperationException("Inventory cannot be removed.");
            foreach (var section in doc.Sections)
            {
                if (section.Key == "products") continue;
                var payload = section.Value.GetRawText();
                if (rows.TryGetValue(section.Key, out var row)) row.Payload = payload;
                else db.Sections.Add(new PosSection { Name = section.Key, Payload = payload });
            }
            foreach (var row in rows.Values.Where(row => !doc.Sections.ContainsKey(row.Name))) db.Sections.Remove(row);
            var state = db.State.Single(s => s.Id == 1);
            state.Revision = checked(state.Revision + 1);
            db.SaveChanges();
        }
        tx.Commit();
        return result;
    });
    private static PosDocument Load(IEnumerable<PosSection> rows)
    {
        var doc = new PosDocument();
        foreach (var row in rows)
        {
            using var json = JsonDocument.Parse(row.Payload);
            doc.Sections.Add(row.Name, json.RootElement.Clone());
        }
        return doc;
    }
    private PosDocument LoadLegacy()
    {
        var path = Path.Combine(DirectoryPath, "pos-data.json");
        if (File.Exists(path))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("Sections", out var sections) || sections.ValueKind != JsonValueKind.Object)
                throw new JsonException("Invalid legacy POS document.");
            return json.RootElement.Deserialize<PosDocument>() ?? throw new JsonException("Empty legacy POS document.");
        }
        var migrated = new PosDocument();
        foreach (var (section, filename) in new[] { ("products", "products.json"), ("customers", "customers.json") })
        {
            var file = Path.Combine(DirectoryPath, filename);
            if (!File.Exists(file)) continue;
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            if (json.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("Invalid legacy section: " + section);
            migrated.Sections.Add(section, json.RootElement.Clone());
        }
        return migrated;
    }
    private static T Execute<T>(Func<T> action)
    {
        try { return action(); }
        catch (Exception ex) when (ex is SqliteException or DbUpdateException or JsonException)
        { throw new IOException("Local POS storage failed. Check the database, disk and legacy data before retrying.", ex); }
    }
}
