using Godot;
using System.Linq;

// Holds the tool of the player. It passes the pointer on to this tool without knowing what it does.
internal sealed class ToolHand(ITool[] tools, Pointing pointing, BuildOverlay overlay)
{
    // Where the pointer was when the tool was shown last, or null if it has to be shown again.
    private Vector2? shown;

    // Null if the player holds none.
    public ITool? Held { get; private set; }
    // What the tool said last.
    public string Status { get; private set; } = "";

    public void Take(Tool? wanted)
    {
        Held?.Clear();
        Held = tools.FirstOrDefault(t => t.Kind == wanted);
        Renew();
    }

    public void Renew() => shown = null;

    // False if nothing changed since the last time.
    public bool Show(Vector2 pixel)
    {
        if (Held == null || shown == pixel) return false;
        shown = pixel;
        overlay.Clear();
        Status = Held.Show(pointing.At(pixel), pixel);
        return true;
    }

    public void Press(Vector2 pixel)
    {
        Held?.Press(pointing.At(pixel), pixel);
        Renew();
    }

    // False if the tool was not at work.
    public bool Release(Vector2 pixel)
    {
        if (Held is not { Works: true } tool) return false;
        tool.Release(pointing.At(pixel), pixel);
        Renew();
        return true;
    }

    public bool Raise(int step) => Renewed(Held?.Raise(step));
    public bool Back() => Renewed(Held?.Back());
    public void Elapse(double seconds) => Renewed(Held?.Elapse(seconds));

    public void Forget()
    {
        Held?.Forget();
        Renew();
    }

    private bool Renewed(bool? changed)
    {
        if (changed != true) return false;
        Renew();
        return true;
    }
}
