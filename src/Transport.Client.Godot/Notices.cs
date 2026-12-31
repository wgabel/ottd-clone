using Godot;

// The latest message to the player and how long it shows, in milliseconds.
internal sealed class Notices
{
    private const ulong Shown = 5000, Pause = 100;
    private ulong until, due;
    public string? Text { get; private set; }

    public void Tell(string message) => (Text, until, due) = (message, Time.GetTicksMsec() + Shown, 0);
    public void Clear() => Text = null;
    // Forgets a message that has shown long enough.
    public void Expire() { if (until < Time.GetTicksMsec()) Text = null; }

    // The line of help changes at most ten times a second. True if it may change now.
    public bool Due()
    {
        if (Time.GetTicksMsec() < due) return false;
        due = Time.GetTicksMsec() + Pause;
        return true;
    }
    // Lets it change at once.
    public void Hurry() => due = 0;
}
