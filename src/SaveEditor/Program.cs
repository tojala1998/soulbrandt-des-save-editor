namespace SaveEditor;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        // A file given on the command line opens straight away. Otherwise the selector comes first: double-clicking a character closes it and
        // opens the editor, and "Load another character" in the editor closes that (asking about unsaved changes) and brings the selector back.
        CharacterSave chosen = args.FirstOrDefault() is string path ? SaveLibrary.ForPath(path) : null;
        while (true)
        {
            if (chosen == null)
            {
                using var selector = new CharacterSelector();
                if (selector.ShowDialog() != DialogResult.OK || selector.Chosen == null) break;
                chosen = selector.Chosen;
            }
            using var editor = new MainForm(chosen);
            chosen = null;
            Application.Run(editor);
            if (!editor.WantsSelector) break;
        }
    }
}
