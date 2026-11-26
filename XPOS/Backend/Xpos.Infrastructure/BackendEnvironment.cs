namespace Xpos.Infrastructure;

public sealed record BackendEnvironment(string Name, string DirectoryPath, bool DemoEnabled)
{
    public static BackendEnvironment Load()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CompylX", "XPOS");
        var mode = Environment.GetEnvironmentVariable("XPOS_ENVIRONMENT") ?? "Development";
        if (mode.Equals("Development", StringComparison.OrdinalIgnoreCase)) return new("Development", root, true);
        if (mode.Equals("Production", StringComparison.OrdinalIgnoreCase)) return new("Production", root + "-Production", false);
        throw new InvalidOperationException("XPOS_ENVIRONMENT must be Development or Production.");
    }
}
