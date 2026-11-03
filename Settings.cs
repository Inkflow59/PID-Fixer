namespace PIDFixer;

/// <summary>User options, persisted in a small text file next to the plugin DLL.</summary>
public static class Settings
{
    public static bool KeepPid { get; set; }

    private static string FilePath => Path.Combine(Path.GetDirectoryName(typeof(Settings).Assembly.Location) ?? ".", "PID-Fixer.ini");

    public static void Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var parts = line.Split('=', 2);
                if (parts.Length != 2)
                    continue;
                var value = parts[1].Trim();
                switch (parts[0].Trim())
                {
                    case "language" when value is "en" or "fr": Loc.Language = value; break;
                    case "keep_pid": KeepPid = value == "1"; break;
                }
            }
        }
        catch { /* settings are optional */ }
    }

    public static void Save()
    {
        try { File.WriteAllLines(FilePath, [$"language={Loc.Language}", $"keep_pid={(KeepPid ? 1 : 0)}"]); }
        catch { /* read-only folder: keep session values only */ }
    }
}
