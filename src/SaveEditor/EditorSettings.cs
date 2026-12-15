namespace SaveEditor;

// The editor's own few settings, kept in %LOCALAPPDATA%\Soulbrandt Save Editor\settings.txt as "name=value" lines.
public static class EditorSettings
{
    static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt Save Editor", "settings.txt");

    // The folder of character files the selector lists instead of Soulbrandt's own folders; null = Soulbrandt's.
    public static string SaveFolder
    {
        get
        {
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath))
                        if (line.StartsWith("saveFolder=")) { var v = line.Substring("saveFolder=".Length).Trim(); return v.Length == 0 ? null : v; }
            }
            catch (Exception) { }
            return null;
        }
        set
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, value == null ? "" : "saveFolder=" + value + "\n");
            }
            catch (Exception) { }
        }
    }
}
