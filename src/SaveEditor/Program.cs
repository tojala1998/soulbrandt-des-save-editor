namespace SaveEditor;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        // --stockpile: open Thomas's stockpile as soon as the editor shows (handy when checking a new build).
        MainForm.OpenStockpileOnStart = args.Contains("--stockpile", StringComparer.OrdinalIgnoreCase);
        args = args.Where(x => !x.Equals("--stockpile", StringComparison.OrdinalIgnoreCase)).ToArray();
        // The game data comes first (first run: "Building editor from your game files"); without it the editor doesn't run.
        if (!MainForm.EnsureGameData()) return;
        // A file given on the command line opens straight away. Otherwise the selector comes first: double-clicking a character closes it and
        // opens the editor, and "Load another character" in the editor closes that (asking about unsaved changes) and brings the selector back.
        // A folder given on the command line is the only one the selector lists; a file opens straight away.
        string folder = args.FirstOrDefault() is string a && Directory.Exists(a) ? a : null;
        CharacterSave chosen = folder == null && args.FirstOrDefault() is string path ? SaveLibrary.ForPath(path) : null;
        while (true)
        {
            if (chosen == null)
            {
                using var selector = new CharacterSelector(folder);
                var r = selector.ShowDialog();
                if (selector.Reload) { folder = null; continue; }   // the folder was changed: list it
                if (r != DialogResult.OK || selector.Chosen == null) break;
                chosen = selector.Chosen;
            }
            using var editor = new MainForm(chosen);
            chosen = null;
            Application.Run(editor);
            if (!editor.WantsSelector) break;
        }
    }
}
