namespace Transport.Persistence;

// The colors a map is painted in. Chosen once for the whole map and saved with it. Gameplay never reads it.
public enum MapStyle { AutumnSteppe, ColdValley, VioletDesert }

public static class MapStyles
{
    private static readonly string[] Names = ["autumn-steppe", "cold-valley", "violet-desert"];
    public static int Count => Names.Length;
    public static string Name(this MapStyle style) => Names[(int)style];

    public static MapStyle Parse(string name) => Array.IndexOf(Names, name) is >= 0 and var i
        ? (MapStyle)i : throw new InvalidDataException($"Unknown style {name}. Choose {string.Join(", ", Names)}.");

    // Every style is equally likely. Mixing keeps neighbouring seeds from taking turns.
    public static MapStyle Of(uint seed)
    {
        uint h = seed ^ 0x6d2b79f5u;
        h = unchecked((h ^ h >> 16) * 0x7feb352du);
        h = unchecked((h ^ h >> 15) * 0x846ca68bu);
        return (MapStyle)((h ^ h >> 16) % (uint)Names.Length);
    }
}
