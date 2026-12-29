using Godot;
using System.Linq;
using Transport.Persistence;

// The colors of the world by role, one set for each style of map. Signals, trains, rails, labels and tools are not here,
// because they look the same on every map.
internal sealed record Palette
{
    public required string Title { get; init; }

    // Kinds of ground from darkest to lightest. Litter lies under trees.
    public required string[] Grass { get; init; }
    public required string[] Earth { get; init; }
    public required string[] Concrete { get; init; }
    public required string[] Litter { get; init; }

    // Mountain rock from dark to light, where the land is dry and where it is wet. Ash lies on the highest summits. Crease
    // is the ink in the gullies of rock.
    public required string[] Cliff { get; init; }
    public required string[] Slate { get; init; }
    // Rock of other kinds of mountains from dark to light: tables with a stripe, towers and volcanoes.
    public required string[] Mesa { get; init; }
    public required string[] Pillar { get; init; }
    public required string[] Basalt { get; init; }
    public required string[] Ash { get; init; }
    public required string Crease { get; init; }

    // Lakes from the shore to the deep, their pale waves, and the mud and murky puddles of swamps from dark to light.
    public required string[] Water { get; init; }
    public required string Ripple { get; init; }
    public required string[] Mud { get; init; }
    public required string[] Reeds { get; init; }
    // Beaches and dunes from dark to light.
    public required string[] Sand { get; init; }
    // Old roads: their surface from dark to light, and what is left of the painted line.
    public required string[] Asphalt { get; init; }
    public required string Marking { get; init; }
    // The ground of places, a dark and a light tone for each kind in the order of ActorKind. A Rift has the tones of its station.
    public required string[] Places { get; init; }

    // Shade multiplies a color and is mixed with a deep tone. It is always cooler than the sunlit side.
    public required string Shade { get; init; }
    public required string Deep { get; init; }
    // The first step of ambient occlusion.
    public required string Corner { get; init; }
    public required string Haze { get; init; }
    // Only for land with textures: shade below a surface, shade that the sky reaches, and the light of the sun.
    public string[] Daytime { get; init; } = ["000000", "000000", "000000"];

    // Plants. Few trees are bright. Blades is the color grass ink is made from.
    public required string[] Pines { get; init; }
    public required string BrightPine { get; init; }
    public required string[] Leaves { get; init; }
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

    // The same map with textures. Only the ground and the light have colors for it, and models keep theirs.
    public static Palette? Textured(MapStyle style) => style == MapStyle.AutumnSteppe ? AutumnSteppeTextured : null;

    // Shaders work in display space, so colors go to them as they are written.
    public static Vector3 Paint(string color) => new Color(color) is var c ? new(c.R, c.G, c.B) : default;
    public static Vector3[] Paint(string[] colors) => [.. colors.Select(Paint)];

    // Straw and olive under blue-violet shade, with rust.
    private static readonly Palette AutumnSteppe = new()
    {
        Title = "Autumn steppe",
        Grass = ["565156", "716a55", "8d8459", "a59a66", "bdae78"],
        Earth = ["5a4248", "77524b", "8a6954", "a28263"],
        Concrete = ["67616f", "857f86", "a19a97", "b8aea2"],
        Litter = ["54484e", "7d6852"],
        Mesa = ["8a4a38", "b86f4e", "d39a72"], Pillar = ["8c7a66", "b8a486"], Basalt = ["4a4248", "6f6468"],
        Cliff = ["78544c", "a17863"], Slate = ["787085", "a89c9e"], Ash = ["ccc2bd", "ebe0cf"], Crease = "2b1a26",
        Water = ["56707c", "41586c", "31425a"], Ripple = "b9c3bd", Mud = ["3f3438", "544640", "6b5b48"], Reeds = ["8c8354", "b39c62", "6b4a3a"], Sand = ["b08f68", "cdae7f", "e2ca9c"],
        Asphalt = ["5a5560", "6e6a72", "85807f"], Marking = "b99f78",
        Places = ["3b353d", "62554f", "6f4436", "91604a", "6a6879", "8b8894", "a48f78", "cbb797", "7c5a3c", "c0a166", "5f6b3d", "939a55", "948a86", "bcb1a6", "4e3d39", "77594b", "38323a", "5f554e", "615a66", "8c8288", "5c7280", "9db0ac", "7a5a78", "b594a2", "524e5a", "7c7680", "76748c", "c0bccb", "50648a", "93a5c0", "6c6046", "a5946c"],
        Shade = "7a72a6", Deep = "2b2850", Corner = "a294c4", Haze = "80828f",
        Pines = ["4c5a49", "56634a", "455249"], BrightPine = "7c6a4a", Leaves = ["7c7148", "6f6b4a", "8a6a4c"], Bark = "b3a08e",
        Blades = "6f6b3e", Tips = ["8f9a5e", "a39a68", "5f7678", "b08358"], Fern = ["5d7a62", "8f9f5e"],
        Petals = ["e3d6b8", "cf8450", "9a80b0"], Stems = ["6f7048", "7f8250"], Tuft = ["99905c", "a89a66", "8a8255", "b5a670"],
        Rock = "b5aa9e", Rubble = ["a39a94", "938b8c", "b0a598"], Bed = "453c46",
        Planks = ["97795f", "7a6153", "8a6c58"], Sheets = ["a59a90", "8b8788", "a8583c"], Trim = "dcc8a0", Footing = "bfae98", Brick = "a85c4c"
    };

    // Olive, ochre and cream in a low warm sun, with blue-green shade.
    private static readonly Palette AutumnSteppeTextured = AutumnSteppe with
    {
        Grass = ["566a35", "76863a", "9d9a3f", "c4ad4e", "e0c882"],
        Earth = ["6a4a3c", "946a48", "b88d5c", "d6b27e"],
        Concrete = ["7b7068", "9c8d7b", "bba98e", "d6c4a2"],
        Litter = ["46502f", "6f6a38"],
        Mesa = ["94543c", "b9744e", "d9a47a"], Pillar = ["94795c", "ccb088"], Basalt = ["544a52", "86767a"],
        Cliff = ["7d5a4a", "c69a74"], Slate = ["6b7084", "b3aba6"], Ash = ["cfc6c0", "f0e6d4"],
        Water = ["4c9f9a", "28697a", "183f58"], Ripple = "e6ecdc", Mud = ["453f38", "5f5740", "7a6c4a"], Sand = ["c49a5c", "dfba76", "f0d79c"],
        Shade = "6c8a96", Deep = "1f3a4c", Corner = "93a8b4", Haze = "93a9cc", Daytime = ["5c6b8f", "8091ad", "9e8052"]
    };

    // Moss and deep teal, with a little orange.
    private static readonly Palette ColdValley = new()
    {
        Title = "Cold valley",
        Grass = ["38534f", "4b6a57", "62805e", "7f976b", "a0b07e"],
        Earth = ["3f484a", "56594f", "706d5a", "8d846a"],
        Concrete = ["55656c", "71828a", "8d9b9d", "a7b1ac"],
        Litter = ["33474a", "5c6a52"],
        Mesa = ["7a5248", "a37662", "c2a085"], Pillar = ["6f7468", "9da08c"], Basalt = ["37464e", "586a70"],
        Cliff = ["6a6458", "94897a"], Slate = ["5c7078", "8c9c9e"], Ash = ["bccbcc", "e2e8dc"], Crease = "14262e",
        Water = ["3f7280", "2c596e", "1d4158"], Ripple = "b4d0cc", Mud = ["2b3432", "3c4538", "545741"], Reeds = ["6f8a55", "a3a566", "5a4634"], Sand = ["848672", "a3a48b", "bbbaa0"],
        Asphalt = ["43525a", "566870", "6f8084"], Marking = "b0a67e",
        Places = ["262f33", "4e5553", "6a473a", "8b6450", "596a78", "7f909c", "9c9a86", "c6c2a6", "66593f", "aca36c", "4a6644", "748f5e", "87908f", "b4bab4", "41403a", "6a6352", "262d30", "4a504c", "50606a", "7f8c90", "3f7480", "8fbab4", "6a5a74", "a392a4", "3f484e", "6a7376", "6a7c8c", "bccbd2", "3f5c84", "84a0bc", "5a5c44", "949468"],
        Shade = "5a8299", Deep = "0e2c40", Corner = "86acba", Haze = "7b8f96",
        Pines = ["2f5450", "386052", "2b4c4d"], BrightPine = "7f7850", Leaves = ["5f7a50", "4f6e50", "86784e"], Bark = "a3a596",
        Blades = "4a6a48", Tips = ["7f9f68", "98a870", "4f8286", "c08a4e"], Fern = ["3f7a68", "7fa060"],
        Petals = ["e9e6cf", "dc8c42", "8fa6c4"], Stems = ["52704c", "658254"], Tuft = ["7d9260", "8f9f68", "6e8458", "a3ad78"],
        Rock = "a3aeac", Rubble = ["8f9c9e", "7f8c90", "a0aaa6"], Bed = "303e42",
        Planks = ["82796a", "68655c", "766b5e"], Sheets = ["8d9ba0", "72848c", "9a6a48"], Trim = "d3d2ba", Footing = "a5aea8", Brick = "8a6458"
    };

    // Pale peach land and purple shade, with blue-green trees. The land leans to orange to stay away from the stop light.
    private static readonly Palette VioletDesert = new()
    {
        Title = "Violet desert",
        Grass = ["8a627a", "a57974", "b08c7b", "bfa289", "d0ba9f"],
        Earth = ["74506a", "886272", "9a7470", "ad8876"],
        Concrete = ["83708f", "a08ba0", "bba4aa", "d0bab0"],
        Litter = ["6b4d6c", "94756c"],
        Mesa = ["9c4c56", "cc7a68", "e6ae8c"], Pillar = ["a07c6c", "d0a98c"], Basalt = ["4c3a56", "74607c"],
        Cliff = ["8f5c70", "bf8c7e"], Slate = ["7a628e", "ac94ac"], Ash = ["dcc6c8", "f6e6d4"], Crease = "331a3c",
        Water = ["5d7a96", "4a5c86", "3a4170"], Ripple = "d8cfe0", Mud = ["4a3148", "5f4252", "7a5a5c"], Reeds = ["8f9470", "c4aa78", "6e4450"], Sand = ["d3ab95", "ecccac", "fae6c8"],
        Asphalt = ["6a566f", "806b82", "9a8494"], Marking = "d9b796",
        Places = ["433645", "65505f", "7f4438", "a66a52", "75688c", "9c8fae", "b99a92", "e2c9b2", "86583f", "dcae5c", "6b7350", "9aa266", "a3919c", "cdbcc0", "59403f", "84604f", "40303e", "6a525c", "6a5670", "9c869a", "5f708c", "a6b4c0", "8a5480", "c896a8", "564660", "85708a", "7c74a0", "ccc0da", "56609a", "9ea6d0", "78604c", "b89a74"],
        Shade = "8464a8", Deep = "2e1a58", Corner = "ab8ccb", Haze = "968ba6",
        Pines = ["42606e", "4d6d74", "3b5569"], BrightPine = "7c668a", Leaves = ["5f8080", "6f8a80", "86708c"], Bark = "cdb0a4",
        Blades = "7a6a5c", Tips = ["8aa08a", "b09a70", "5f8f98", "a8709a"], Fern = ["4f8488", "88a890"],
        Petals = ["fbeed2", "f0c060", "a878c8"], Stems = ["7a7a5c", "8f8c68"], Tuft = ["b0a070", "c0ac78", "a09268", "ccb888"],
        Rock = "cfb0a8", Rubble = ["b39ca6", "a08a9c", "c0aaac"], Bed = "54405a",
        Planks = ["a07868", "845f5c", "926a62"], Sheets = ["a898ac", "8c80a0", "a86a5c"], Trim = "f0dcb4", Footing = "ccb0a8", Brick = "a0607a"
    };
}
