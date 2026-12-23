using Transport.World;

namespace Transport.Presentation;

// Shared immutable fixture for the terminal and desktop clients.
public static class Preview
{
    public static readonly Window Bounds = new(PineCrossing.Line.X1, -120, PineCrossing.Line.X2, 120);
    public static readonly Corridor Rail = new(Bounds.Left, 0, Bounds.Right, 0, 8, Structure.Surface);
    public static ScenerySnapshot Scene(uint seed, bool railway) =>
        new(seed, 1, [new Forest(0, 0, 105, 58291, 80, 0)], railway ? [Rail] : []);
}
