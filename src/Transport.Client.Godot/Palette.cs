using Godot;
using System.Linq;

// The plan view, a flat drawing of the railway. Go and stop are the only pure green and red in it.
internal static class PlanColors
{
    public const string Land = "e6dfc4", Water = "b4ced6", Rock = "bbb6aa";
    public static readonly Color Ground = new(Land), Ink = new("1c2624"), Soft = new("5a625c"), Rail = new("4b4a42"), Claim = new("1287c9"), Floor = new("fffdf4"),
        Go = new("0a9a3c"), Stop = new("d9201a"), Empty = new("85867f");
    // Dark enough for pale land. In the order of Resource: food, lumber, clay, coal, iron, bricks and steel.
    private static readonly Color[] goods = [new("cf8f00"), new("8a6400"), new("7a4b9a"), new("3b4a5c"), new("7d2e4e"), new("b0481f"), new("2b7886")];
    public static Color Of(Transport.Simulation.Resource resource) => goods[(int)resource];
}

// The colors of the world by role. Signals, trains, rails, labels and tools are not here.
internal sealed record Palette
{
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
    // The ground of places, a dark and a light tone for each kind in the order of ActorKind.
    public required string[] Places { get; init; }

    // Shade multiplies a color and is mixed with a deep tone. It is always cooler than the sunlit side.
    public required string Shade { get; init; }
    public required string Deep { get; init; }
    // The first step of ambient occlusion.
    public required string Corner { get; init; }
    public required string Haze { get; init; }
    // Snow and the rock between it. Only the detail lab has them.
    public string Snow { get; init; } = "eef2f6";
    public string Bare { get; init; } = "2a2e33";
    // Only for land with textures: shade below a surface, shade that the sky reaches, and the light of the sun. The last two add up to the
    // light on level land, so what the shade loses the sun must gain.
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

    // Buildings of the city: plaster, painted walls of towers, tiles, old copper, tin, and the concrete of flats.
    public required string[] Walls { get; init; }
    public required string[] Paints { get; init; }
    public required string[] Tiles { get; init; }
    public required string[] Copper { get; init; }
    public required string[] Tin { get; init; }
    public required string[] Slabs { get; init; }

    // Shaders work in display space, so colors go to them as they are written.
    public static Vector3 Paint(string color) => new Color(color) is var c ? new(c.R, c.G, c.B) : default;
    public static Vector3[] Paint(string[] colors) => [.. colors.Select(Paint)];

    // Straw and olive under blue-violet shade, with rust. Models always have these colors, and the land of the comic book too.
    public static readonly Palette Comic = new()
    {
        Grass = ["565156", "716a55", "8d8459", "a59a66", "bdae78"],
        Earth = ["5a4248", "77524b", "8a6954", "a28263"],
        Concrete = ["67616f", "857f86", "a19a97", "b8aea2"],
        Litter = ["54484e", "7d6852"],
        Mesa = ["8a4a38", "b86f4e", "d39a72"], Pillar = ["8c7a66", "b8a486"], Basalt = ["4a4248", "6f6468"],
        Cliff = ["78544c", "a17863"], Slate = ["787085", "a89c9e"], Ash = ["ccc2bd", "ebe0cf"], Crease = "2b1a26",
        Water = ["56707c", "41586c", "31425a"], Ripple = "b9c3bd", Mud = ["3f3438", "544640", "6b5b48"], Reeds = ["8c8354", "b39c62", "6b4a3a"], Sand = ["b08f68", "cdae7f", "e2ca9c"],
        Asphalt = ["5a5560", "6e6a72", "85807f"], Marking = "b99f78",
        Places = ["a48f78", "cbb797", "3b353d", "62554f", "7c5a3c", "c0a166", "7a6044", "b3966a", "94683f", "c79b68", "7d4c3c", "a8705a", "6f4436", "91604a", "6a6879", "8b8894"],
        Shade = "7a72a6", Deep = "2b2850", Corner = "a294c4", Haze = "80828f",
        Pines = ["4c5a49", "56634a", "455249"], BrightPine = "7c6a4a", Leaves = ["7c7148", "6f6b4a", "8a6a4c"], Bark = "b3a08e",
        Blades = "6f6b3e", Tips = ["8f9a5e", "a39a68", "5f7678", "b08358"], Fern = ["5d7a62", "8f9f5e"],
        Petals = ["e3d6b8", "cf8450", "9a80b0"], Stems = ["6f7048", "7f8250"], Tuft = ["99905c", "a89a66", "8a8255", "b5a670"],
        Rock = "b5aa9e", Rubble = ["a39a94", "938b8c", "b0a598"], Bed = "453c46",
        Planks = ["97795f", "7a6153", "8a6c58"], Sheets = ["a59a90", "8b8788", "a8583c"], Trim = "dcc8a0", Footing = "bfae98", Brick = "a85c4c",
        Walls = ["cdbd9c", "c4b08c", "b89f7c", "d8cdb4"], Paints = ["5b8c84", "a8646a", "c0924e", "5a6f80"], Tiles = ["a5684e", "8f5a47", "b27c5a"],
        Copper = ["4f7570", "5c8179", "486862"], Tin = ["7d6a5c", "8f8578", "6c7370"], Slabs = ["b9b4a6", "c4b9a2", "9fa6a2"]
    };

    // The land with textures. Olive, ochre and cream in a low warm sun, with blue-green shade.
    public static readonly Palette Textured = Comic with
    {
        Grass = ["566a35", "76863a", "9d9a3f", "c4ad4e", "e0c882"],
        Earth = ["6a4a3c", "946a48", "b88d5c", "d6b27e"],
        Concrete = ["7b7068", "9c8d7b", "bba98e", "d6c4a2"],
        Litter = ["46502f", "6f6a38"],
        Mesa = ["94543c", "b9744e", "d9a47a"], Pillar = ["94795c", "ccb088"], Basalt = ["544a52", "86767a"],
        Cliff = ["7d5a4a", "c69a74"], Slate = ["6b7084", "b3aba6"], Ash = ["cfc6c0", "f0e6d4"],
        Water = ["4c9f9a", "28697a", "183f58"], Ripple = "e6ecdc", Mud = ["453f38", "5f5740", "7a6c4a"], Sand = ["c49a5c", "dfba76", "f0d79c"],
        Shade = "6c8a96", Deep = "1f3a4c", Corner = "93a8b4", Haze = "93a9cc", Daytime = ["333f5a", "4a5872", "d4b98d"]
    };
}
