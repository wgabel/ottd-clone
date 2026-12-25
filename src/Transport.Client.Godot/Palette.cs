using Godot;
using System.Linq;
using Transport.Persistence;

// The colors of the world by role, one set for each style of map. Signals, trains, rails, labels and tools are not here,
// because they look the same on every map.
internal sealed record Palette
{
    public required string Title { get; init; }

    // Bare ground from darkest to lightest, the splats on it, and the rare odd dab.
    public required string[] Ground { get; init; }
    public required string[] Grass { get; init; }
    public required string[] Earth { get; init; }
    public required string[] Concrete { get; init; }
    public required string ColdDab { get; init; }
    public required string WarmDab { get; init; }

    // Shade multiplies a color and is mixed with a deep tone. It is always cooler than the sunlit side.
    public required string Shade { get; init; }
    public required string Deep { get; init; }
    // The first step of ambient occlusion.
    public required string Corner { get; init; }
    public required string Haze { get; init; }

    // Plants. Few trees are bright. Blades is the color grass ink is made from.
    public required string[] Pines { get; init; }
    public required string BrightPine { get; init; }
    public required string Bark { get; init; }
    public required string Blades { get; init; }
    public required string[] Tips { get; init; }
    public required string[] Fern { get; init; }
    public required string[] Petals { get; init; }
    public required string[] Stems { get; init; }
    public required string[] Tuft { get; init; }

    public required string Rock { get; init; }
    public required string[] Rubble { get; init; }
    public required string Bed { get; init; }

    // Depots.
    public required string[] Planks { get; init; }
    public required string[] Sheets { get; init; }
    public required string Trim { get; init; }
    public required string Footing { get; init; }
    public required string Brick { get; init; }

    public static Palette Of(MapStyle style) => style switch
    {
        MapStyle.ColdValley => ColdValley,
        MapStyle.VioletDesert => VioletDesert,
        _ => AutumnSteppe
    };

    // Shaders work in display space, so colors go to them as they are written.
    public static Vector3 Paint(string color) => new Color(color) is var c ? new(c.R, c.G, c.B) : default;
    public static Vector3[] Paint(string[] colors) => [.. colors.Select(Paint)];

    // Straw and olive under blue-violet shade, with rust.
    private static readonly Palette AutumnSteppe = new()
    {
        Title = "Autumn steppe",
        Ground = ["4f4b56", "615c58", "736c55", "857d57", "948b5e", "a59a66", "b5a771", "c6b583"],
        Grass = ["565156", "716a55", "8d8459", "a59a66", "bdae78"],
        Earth = ["5a4248", "77524b", "8a6954", "a28263"],
        Concrete = ["67616f", "857f86", "a19a97", "b8aea2"],
        ColdDab = "5f7480", WarmDab = "b07a52",
        Shade = "7a72a6", Deep = "2b2850", Corner = "a294c4", Haze = "80828f",
        Pines = ["4c5a49", "56634a", "455249"], BrightPine = "7c6a4a", Bark = "b3a08e",
        Blades = "6f6b3e", Tips = ["8f9a5e", "a39a68", "5f7678", "b08358"], Fern = ["5d7a62", "8f9f5e"],
        Petals = ["e3d6b8", "cf8450", "9a80b0"], Stems = ["6f7048", "7f8250"], Tuft = ["99905c", "a89a66", "8a8255", "b5a670"],
        Rock = "b5aa9e", Rubble = ["a39a94", "938b8c", "b0a598"], Bed = "453c46",
        Planks = ["97795f", "7a6153", "8a6c58"], Sheets = ["a59a90", "8b8788", "a8583c"], Trim = "dcc8a0", Footing = "bfae98", Brick = "a85c4c"
    };

    // Moss and deep teal, with a little orange.
    private static readonly Palette ColdValley = new()
    {
        Title = "Cold valley",
        Ground = ["2f4a4c", "3c5a53", "4a6957", "5a785b", "6b8762", "7f976b", "95a878", "adba8a"],
        Grass = ["38534f", "4b6a57", "62805e", "7f976b", "a0b07e"],
        Earth = ["3f484a", "56594f", "706d5a", "8d846a"],
        Concrete = ["55656c", "71828a", "8d9b9d", "a7b1ac"],
        ColdDab = "4a8088", WarmDab = "b58a56",
        Shade = "5a8299", Deep = "0e2c40", Corner = "86acba", Haze = "7b8f96",
        Pines = ["2f5450", "386052", "2b4c4d"], BrightPine = "7f7850", Bark = "a3a596",
        Blades = "4a6a48", Tips = ["7f9f68", "98a870", "4f8286", "c08a4e"], Fern = ["3f7a68", "7fa060"],
        Petals = ["e9e6cf", "dc8c42", "8fa6c4"], Stems = ["52704c", "658254"], Tuft = ["7d9260", "8f9f68", "6e8458", "a3ad78"],
        Rock = "a3aeac", Rubble = ["8f9c9e", "7f8c90", "a0aaa6"], Bed = "303e42",
        Planks = ["82796a", "68655c", "766b5e"], Sheets = ["8d9ba0", "72848c", "9a6a48"], Trim = "d3d2ba", Footing = "a5aea8", Brick = "8a6458"
    };

    // Pale peach land and purple shade, with blue-green trees. The land leans to orange to stay away from the stop light.
    private static readonly Palette VioletDesert = new()
    {
        Title = "Violet desert",
        Ground = ["835c78", "946a76", "a57974", "ab8677", "b69480", "bfa289", "c9b096", "d3bea5"],
        Grass = ["8a627a", "a57974", "b08c7b", "bfa289", "d0ba9f"],
        Earth = ["74506a", "886272", "9a7470", "ad8876"],
        Concrete = ["83708f", "a08ba0", "bba4aa", "d0bab0"],
        ColdDab = "6a93a0", WarmDab = "a86a98",
        Shade = "8464a8", Deep = "2e1a58", Corner = "ab8ccb", Haze = "968ba6",
        Pines = ["42606e", "4d6d74", "3b5569"], BrightPine = "7c668a", Bark = "cdb0a4",
        Blades = "7a6a5c", Tips = ["8aa08a", "b09a70", "5f8f98", "a8709a"], Fern = ["4f8488", "88a890"],
        Petals = ["fbeed2", "f0c060", "a878c8"], Stems = ["7a7a5c", "8f8c68"], Tuft = ["b0a070", "c0ac78", "a09268", "ccb888"],
        Rock = "cfb0a8", Rubble = ["b39ca6", "a08a9c", "c0aaac"], Bed = "54405a",
        Planks = ["a07868", "845f5c", "926a62"], Sheets = ["a898ac", "8c80a0", "a86a5c"], Trim = "f0dcb4", Footing = "ccb0a8", Brick = "a0607a"
    };
}
