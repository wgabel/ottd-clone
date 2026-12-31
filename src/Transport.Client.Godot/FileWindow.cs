using Godot;
using System;

// Asks the player which file to open or save.
internal sealed partial class FileWindow : FileDialog
{
    private string subject = "", usual = "";

    public event Action<string>? OpenChosen, SaveChosen;

    public FileWindow()
    {
        (Access, UseNativeDialog) = (AccessEnum.Filesystem, true);
        FileSelected += file => (FileMode == FileModeEnum.SaveFile ? SaveChosen : OpenChosen)?.Invoke(file);
    }

    // What the files hold, such as "game", the name for a new file, and the filters of the system.
    public void Expect(string what, string name, params string[] filters)
    {
        (subject, usual, Filters) = (what, name, filters);
        CurrentFile = "";
    }

    public void Ask(bool save)
    {
        FileMode = save ? FileModeEnum.SaveFile : FileModeEnum.OpenFile;
        Title = $"{(save ? "Save" : "Open")} {subject}";
        if (save && string.IsNullOrEmpty(CurrentFile)) CurrentFile = usual;
        PopupCentered(new Vector2I(820, 520));
    }
}
