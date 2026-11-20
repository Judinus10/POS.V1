using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Xpos.UI.Models;

internal sealed class PosDocument
{
    public PosDocument() { }
    public Dictionary<string, JsonElement> Sections { get; init; } = [];
    public bool Contains(string name) => Sections.ContainsKey(name);
    public T Get<T>(string name, Func<T> fallback) => Sections.TryGetValue(name, out var value)
        ? value.Deserialize<T>() ?? throw new JsonException($"The {name} section is empty.") : fallback();
    internal bool IsDirty { get; private set; }
    public void Set<T>(string name, T value)
    {
        Sections[name] = JsonSerializer.SerializeToElement(value);
        IsDirty = true;
    }
}

internal static class LocalPosStore
{
    internal static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CompylX", "XPOS");
    private static readonly string StorePath = Path.Combine(DirectoryPath, "pos-data.json");
    private static readonly string MutexName = "CompylX.XPOS." +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(StorePath.ToUpperInvariant())));

    internal static long Generation { get; private set; }
    internal static string Stamp { get { var f = new FileInfo(StorePath); return f.Exists ? $"{f.LastWriteTimeUtc.Ticks}:{f.Length}:{Generation}" : $"missing:{Generation}"; } }
    internal static T ReadDocument<T>(Func<PosDocument, T> read) => Locked(() => read(Load()));
    internal static T Read<T>(string section, Func<T> fallback) => Locked(() => Load().Get(section, fallback));

    internal static T Update<T>(Func<PosDocument, T> change) => Locked(() =>
    {
        var document = Load();
        var result = change(document);
        if (!document.IsDirty && File.Exists(StorePath)) return result;
        Directory.CreateDirectory(DirectoryPath);
        var temporary = StorePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                JsonSerializer.Serialize(stream, document);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, StorePath, overwrite: true);
            Generation++;
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return result;
    });

    private static T Locked<T>(Func<T> action)
    {
        using var mutex = new Mutex(false, MutexName);
        var acquired = false;
        try
        {
            try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(15)); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) throw new IOException("The local POS data is busy. Try again.");
            try { return action(); }
            catch (JsonException error) { throw new IOException("The local POS data is invalid. Restore a valid backup before continuing.", error); }
        }
        finally { if (acquired) mutex.ReleaseMutex(); }
    }

    private static PosDocument Load()
    {
        if (File.Exists(StorePath))
        {
            var document = JsonSerializer.Deserialize<PosDocument>(File.ReadAllText(StorePath));
            if (document?.Sections == null) throw new JsonException("The POS data file is invalid.");
            return document;
        }
        var migrated = new PosDocument();
        foreach (var (section, filename) in new[] { ("products", "products.json"), ("customers", "customers.json") })
        {
            var path = Path.Combine(DirectoryPath, filename);
            if (!File.Exists(path)) continue;
            using var source = JsonDocument.Parse(File.ReadAllText(path));
            migrated.Sections[section] = source.RootElement.Clone();
        }
        return migrated;
    }
}
