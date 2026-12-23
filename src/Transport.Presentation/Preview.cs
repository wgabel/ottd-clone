using Transport.World;

namespace Transport.Presentation;

// Shared immutable fixture for the terminal and desktop clients.
public static class Preview
{
    public static readonly Window Bounds = new(-144, -120, 144, 120);

    public static ScenerySnapshot Scene(uint seed, bool railway) =>
        new(seed, 1, [new Forest(0, 0, 105, 58291, 80, 0)], []) { Alignment = railway ? PineCrossing.Line : null };
}
