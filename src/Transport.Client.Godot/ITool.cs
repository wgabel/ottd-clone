using Godot;
using Transport.Simulation;

// What a tool can do in the hand of the player. Each tool is a class of its own, so nothing else has to ask which one it is. What a tool
// leaves out does nothing. Points are places on the map and pixels places on the screen.
internal interface ITool
{
    Tool Kind { get; }

    // Draws what a click would do here and says it in words.
    string Show(BuildPoint point, Vector2 pixel);
    // The left button went down over the land.
    void Press(BuildPoint point, Vector2 pixel);

    // While it is true, the left button works on the land, which stays still. Release says that the button went up.
    bool Works => false;
    void Release(BuildPoint point, Vector2 pixel) { }
    // Goes on while the player holds the tool. True if the land changed.
    bool Elapse(double seconds) => false;
    // Shift and the wheel, up or down. False if the tool has no use for them.
    bool Raise(int step) => false;

    // What the right button would take back, in words, or null if nothing was begun.
    string? Undoes => null;
    // Takes one step back. False if nothing was begun.
    bool Back() => false;
    // Drops what was begun.
    void Forget() { }
    // Leaves the tool as the player finds it when they take it.
    void Clear() => Forget();
}
