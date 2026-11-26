using System.Text.Json;

namespace Xpos.UI.Models;

// Compatibility contract for existing atomic multi-module operations.
public sealed class PosDocument
{
    public Dictionary<string, JsonElement> Sections { get; init; } = [];
    public bool Contains(string name) => Sections.ContainsKey(name);
    public T Get<T>(string name, Func<T> fallback) => Sections.TryGetValue(name, out var value)
        ? value.Deserialize<T>() ?? throw new JsonException($"The {name} section is empty.") : fallback();
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsDirty { get; private set; }
    public void Set<T>(string name, T value)
    {
        Sections[name] = JsonSerializer.SerializeToElement(value);
        IsDirty = true;
    }
}

public interface IPosStore
{
    string DirectoryPath { get; }
    long Revision { get; }
    T Read<T>(Func<PosDocument, T> read);
    T Update<T>(Func<PosDocument, T> change);
}

// Existing callers keep their API while storage is selected at the composition root.
internal static class LocalPosStore
{
    private static IPosStore? store;
    private static Func<string> operatorName = () => "Operator";
    private static IPosStore Store => store ?? throw new InvalidOperationException("The POS backend has not been initialized.");
    internal static void Configure(IPosStore implementation, Func<string>? currentOperator = null)
    {
        ArgumentNullException.ThrowIfNull(implementation);
        if (Interlocked.CompareExchange(ref store, implementation, null) != null)
            throw new InvalidOperationException("The POS backend is already initialized.");
        operatorName = currentOperator ?? (() => "Operator");
    }
    internal static string DirectoryPath => Store.DirectoryPath;
    internal static string CurrentOperator => operatorName();
    internal static long Generation => Store.Revision;
    internal static string Stamp => $"sqlite:{Store.Revision}";
    internal static T ReadDocument<T>(Func<PosDocument, T> read) => Store.Read(read);
    internal static T Read<T>(string section, Func<T> fallback) => Store.Read(d => d.Get(section, fallback));
    internal static T Update<T>(Func<PosDocument, T> change) => Store.Update(change);
}
